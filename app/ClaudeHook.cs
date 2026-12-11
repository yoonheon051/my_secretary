// Claude Code 훅 → 나몰빼미 연결 (Python 판 claude_hook.py)
//
// ~/.claude/settings.json 의 훅이 이 프로그램을 부름:  my_secretary.exe --claude-hook <이벤트>
// Claude Code 가 넘겨주는 JSON(stdin)을 읽어서 상태 파일에 세션 상태와 최근 이벤트를 적음.
// 작업 시작은 UserPromptSubmit(메시지 보냄)과 PreToolUse(도구 사용) 중 먼저 오는 것으로 봄.
// 나몰빼미는 이 파일이 바뀌었는지만 보고 반응함 (고민하는 모습 / 작업 끝 알림 / 확인 대기 알림).
// 상태 파일은 OneDrive 밖(%LOCALAPPDATA%\my_secretary)에 둠: 동기화가 파일을 잡고 있으면 덮어쓰기가 실패해서.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;

namespace MySecretary
{
    public static class ClaudeHook
    {
        static readonly string DATA = Path.GetDirectoryName(Cfg.CLAUDE_STATUS);
        static readonly string STATUS = Cfg.CLAUDE_STATUS;
        static readonly string LOG = Path.Combine(DATA, "claude_hook.log");  // 훅이 불린 기록 (문제 확인용, 커지면 비움)
        const int KEEP_EVENTS = 20;
        const double STALE_SEC = 6 * 3600;  // 이만큼 소식 없는 세션은 지움 (Stop 없이 꺼진 세션)

        static void Log(params object[] parts)
        {
            try
            {
                if (File.Exists(LOG) && new FileInfo(LOG).Length > 64 * 1024)
                    File.Delete(LOG);
                File.AppendAllText(LOG, $"{DateTime.Now:MM-dd HH:mm:ss} " + string.Join(" ", parts) + "\n", new UTF8Encoding(false));
            }
            catch (Exception) { }
        }

        /// 내용을 다 만든 뒤 임시 파일에 한 번에 쓰고 바꿔 끼움. 나몰빼미가 읽는 중이면 잠깐 기다렸다 다시
        static void Save(JsonObject st)
        {
            string tmp = $"{STATUS}.{Environment.ProcessId}.tmp";
            File.WriteAllText(tmp, st.ToJsonString(), new UTF8Encoding(false));
            for (int i = 0; i < 20; i++)
            {
                try
                {
                    File.Move(tmp, STATUS, true);
                    return;
                }
                catch (IOException) { Thread.Sleep(50); }
                catch (UnauthorizedAccessException) { Thread.Sleep(50); }
            }
            try { File.Delete(tmp); } catch (Exception) { }
        }

        public static void Run(string evt)
        {
            try
            {
                Handle(evt);
            }
            catch (Exception e)  // 훅이 실패해도 Claude 작업은 그대로 진행되게 (원인만 기록)
            {
                Log("error", T.Cut(e.ToString(), 150));
            }
        }

        static void Handle(string evt)
        {
            Directory.CreateDirectory(DATA);
            JsonObject data;
            try
            {
                using var stdin = Console.OpenStandardInput();
                using var ms = new MemoryStream();
                stdin.CopyTo(ms);
                string text = Encoding.UTF8.GetString(ms.ToArray()).TrimStart('﻿');  // 앞에 BOM 이 붙어 와도 읽게
                data = (string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text) as JsonObject) ?? new JsonObject();
            }
            catch (Exception e)
            {
                Log("stdin-error", evt, T.Cut(e.Message, 80));
                data = new JsonObject();
            }
            string sid0 = J.Str(data, "session_id") ?? "";
            Log(evt, T.Cut(sid0, 8), Path.GetFileName((J.Str(data, "cwd") ?? "").TrimEnd('\\', '/')));
            var next = Apply(J.ReadFile(STATUS), evt, data, T.Now());
            if (next != null)
                Save(next);
        }

        /// 지금 상태 + 훅 이벤트 → 새 상태 (파일을 건드리지 않음). 다시 쓸 필요가 없으면 null
        internal static JsonObject Apply(JsonObject st, string evt, JsonObject data, double now)
        {
            st ??= new JsonObject();
            data ??= new JsonObject();
            string sid = J.Str(data, "session_id") is string s && s.Length > 0 ? s : "unknown";
            string cwd = J.Str(data, "cwd") ?? "";
            var sessions = new JsonObject();
            foreach (var kv in J.Obj(st, "sessions") ?? new JsonObject())
                if (now - J.Num(kv.Value, "t", 0) < STALE_SEC)
                    sessions[kv.Key] = kv.Value?.DeepClone();
            var events = J.Arr(st, "events").Select(e => e?.DeepClone()).ToList();

            if (evt is "UserPromptSubmit" or "PreToolUse")
            {
                var cur = sessions[sid];
                if (cur != null && J.Str(cur, "state") == "working" && now - J.Num(cur, "t", 0) < 60)
                    return null;  // 이미 작업 중으로 적혀 있으면 다시 쓰지 않음 (도구를 쓸 때마다 불리므로)
                sessions[sid] = new JsonObject { ["state"] = "working", ["t"] = now, ["cwd"] = cwd };
            }
            else if (evt is "Stop" or "SessionEnd")
            {
                sessions.Remove(sid);
                bool recent = events.Any(e => J.Str(e, "sid") == sid && J.Str(e, "kind") == "done" && now - J.Num(e, "t", 0) < 3);
                if (evt == "Stop" && !recent)  // 응답이 끝날 때마다 알림 (같은 세션에서 3초 안에 겹치면 한 번만)
                    events.Add(new JsonObject { ["kind"] = "done", ["sid"] = sid, ["cwd"] = cwd, ["t"] = now });
            }
            else if (evt == "Notification")
            {
                string kind = J.Str(data, "notification_type") ?? "";
                if (kind != "idle_prompt")  // '입력 기다리는 중' 알림은 Stop 알림과 겹쳐서 뺌
                    events.Add(new JsonObject
                    {
                        ["kind"] = "waiting", ["sid"] = sid, ["cwd"] = cwd, ["t"] = now,
                        ["message"] = T.Cut(J.Str(data, "message") ?? "", 120),
                    });
                if (sessions[sid] is JsonObject so) so["t"] = now;
            }
            else
            {
                return null;
            }
            return new JsonObject
            {
                ["sessions"] = sessions,
                ["events"] = new JsonArray(events.Skip(Math.Max(0, events.Count - KEEP_EVENTS)).ToArray()),
            };
        }
    }
}

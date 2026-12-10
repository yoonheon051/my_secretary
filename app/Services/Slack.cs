// Slack 알림(DM·멘션) 확인 (Python 판 mascot/slack.py)
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;

namespace MySecretary
{
    public record SlackMsg(string Kind, string Who, string Text, string Channel);

    /// 백그라운드에서 1분마다 '나를 멘션한 글'과 'DM' 중 새로 온 것을 찾음 (읽음 처리하지 않음).
    /// 큐로 ("new", List<SlackMsg>), ("ok", (team, user)), ("err", 메시지) 를 넘김
    public class SlackChecker
    {
        readonly string token;
        readonly ConcurrentQueue<(string kind, object data)> outq;
        public readonly ManualResetEventSlim StopEvt = new(false);
        string me;
        public string Team;
        double since = T.Now();  // 켠 뒤에 온 것만 알림
        readonly Dictionary<string, string> names = new();
        List<string> dms = new();
        double dmsAt;

        public SlackChecker(string token, ConcurrentQueue<(string, object)> outq)
        {
            this.token = token;
            this.outq = outq;
        }

        public void Start() => new Thread(Run) { IsBackground = true, Name = "slack" }.Start();

        /// Slack Web API 호출. 너무 자주 불러서 429(속도 제한)가 오면 알려 준 시간만큼 기다렸다 다시 (최대 3번)
        public static JsonObject Api(string token, string method, Dictionary<string, string> prms = null)
        {
            string url = $"https://slack.com/api/{method}?" + Http.Query(prms ?? new());
            JsonObject data = null;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                try
                {
                    data = JsonNode.Parse(Http.Send(req)) as JsonObject;
                    break;
                }
                catch (HttpError e)
                {
                    if (e.Code != 429 || attempt == 3) throw;
                    int wait = 5;
                    if (e.Resp?.Headers.RetryAfter?.Delta is TimeSpan ts) wait = (int)ts.TotalSeconds;
                    Thread.Sleep(Math.Min(60, Math.Max(1, wait)) * 1000);
                }
            }
            if (!J.Bool(data, "ok", false))
                throw new Exception(J.Str(data, "error") ?? "Slack 오류");
            return data;
        }

        JsonObject ApiCall(string method, Dictionary<string, string> prms = null) => Api(token, method, prms);

        string Name(string uid)
        {
            if (!names.ContainsKey(uid))
            {
                try
                {
                    var u = ApiCall("users.info", new() { ["user"] = uid })["user"];
                    var p = J.Obj(u, "profile");
                    names[uid] = new[] { J.Str(p, "display_name"), J.Str(p, "real_name"), J.Str(u, "name"), uid }.First(x => !string.IsNullOrEmpty(x));
                }
                catch (Exception)
                {
                    names[uid] = uid;
                }
            }
            return names[uid];
        }

        /// <@U123> → @이름 (나를 부른 멘션은 뺌), <https://...|글자> → 글자, 줄바꿈 → 공백
        string Clean(string text)
        {
            text = Regex.Replace(text ?? "", @"<@(\w+)>", m => m.Groups[1].Value == me ? "" : "@" + Name(m.Groups[1].Value));
            text = Regex.Replace(text, @"<[^|>]+\|([^>]+)>", "$1");
            text = Regex.Replace(text, @"<(https?://[^>]+)>", "$1");
            text = text.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");
            return string.Join(" ", text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }

        static double Ts(JsonNode m) => J.Num(m, "ts", 0);

        /// 최근 SLACK_DM_ACTIVE_DAYS 일 안에 대화가 있었던 DM·그룹 DM 방 ID (가끔만 다시 읽음)
        List<string> ActiveDms()
        {
            if (T.Now() - dmsAt < Cfg.SLACK_DM_REFRESH_SEC) return dms;
            var chans = new List<string>();
            string cursor = null;
            while (true)
            {
                var prms = new Dictionary<string, string> { ["types"] = "im,mpim", ["exclude_archived"] = "true", ["limit"] = "200" };
                if (cursor != null) prms["cursor"] = cursor;
                var res = ApiCall("users.conversations", prms);
                chans.AddRange(J.Arr(res, "channels").Select(c => J.Str(c, "id")));
                cursor = J.Str(J.Obj(res, "response_metadata"), "next_cursor");
                if (string.IsNullOrEmpty(cursor)) break;
            }
            double oldest = T.Now() - Cfg.SLACK_DM_ACTIVE_DAYS * 86400;
            var active = new List<string>();
            foreach (var cid in chans.Take(150))
            {
                var msgs = J.Arr(ApiCall("conversations.history", new() { ["channel"] = cid, ["limit"] = "1" }), "messages");
                if (msgs.Count > 0 && Ts(msgs[0]) >= oldest) active.Add(cid);
            }
            dms = active;
            dmsAt = T.Now();
            return active;
        }

        List<SlackMsg> Check()
        {
            if (me == null)
            {
                var info = ApiCall("auth.test");
                me = J.Str(info, "user_id");
                Team = J.Str(info, "team_id");
                outq.Enqueue(("ok", (J.Str(info, "team") ?? "", J.Str(info, "user") ?? "")));
            }
            var found = new List<(double ts, SlackMsg m)>();
            double newest = since;
            // 나를 멘션한 글 (채널·스레드)
            var res = ApiCall("search.messages", new() { ["query"] = $"<@{me}>", ["sort"] = "timestamp", ["sort_dir"] = "desc", ["count"] = "20" });
            foreach (var m in J.Arr(J.Obj(res, "messages"), "matches"))
            {
                double ts = Ts(m);
                var ch = J.Obj(m, "channel");
                if (ts > since && J.Str(m, "user") != me && !(J.Bool(ch, "is_im", false) || J.Bool(ch, "is_mpim", false)))
                {
                    found.Add((ts, new SlackMsg("멘션", Name(J.Str(m, "user") ?? ""), Clean(J.Str(m, "text")), J.Str(ch, "id"))));
                    newest = Math.Max(newest, ts);
                }
            }
            // DM·그룹 DM
            foreach (var cid in ActiveDms())
            {
                var r = ApiCall("conversations.history", new()
                {
                    ["channel"] = cid, ["oldest"] = since.ToString("F6", CultureInfo.InvariantCulture), ["limit"] = "10",
                });
                foreach (var m in J.Arr(r, "messages"))
                {
                    double ts = Ts(m);
                    string user = J.Str(m, "user");
                    if (ts > since && user != null && user != me && !J.Has(m, "subtype"))
                    {
                        found.Add((ts, new SlackMsg("DM", Name(user), Clean(J.Str(m, "text")), cid)));
                        newest = Math.Max(newest, ts);
                    }
                }
            }
            since = newest;
            return found.OrderBy(f => f.ts).Select(f => f.m).ToList();
        }

        void Run()
        {
            while (!StopEvt.IsSet)
            {
                try
                {
                    var nw = Check();
                    if (nw.Count > 0 && !StopEvt.IsSet) outq.Enqueue(("new", nw));
                }
                catch (Exception e)
                {
                    if (!StopEvt.IsSet) outq.Enqueue(("err", e.Message));
                }
                StopEvt.Wait(TimeSpan.FromSeconds(Cfg.SLACK_POLL_SEC));
            }
        }
    }
}

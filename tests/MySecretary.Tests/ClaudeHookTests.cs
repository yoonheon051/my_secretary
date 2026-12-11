// ClaudeHook.Apply: 훅 이벤트가 상태 파일 내용을 어떻게 바꾸는지 (파일은 건드리지 않음)
using System.Linq;
using System.Text.Json.Nodes;
using MySecretary;
using Xunit;

namespace MySecretary.Tests
{
    public class ClaudeHookTests
    {
        const double NOW = 1_800_000_000;

        static JsonObject Data(string sid = "s1", string cwd = @"C:\work\proj") =>
            new() { ["session_id"] = sid, ["cwd"] = cwd };

        static JsonArray Events(JsonObject st) => (JsonArray)st["events"];

        [Fact]
        public void UserPromptSubmit_marks_session_working()
        {
            var st = ClaudeHook.Apply(null, "UserPromptSubmit", Data(), NOW);

            var s = st["sessions"]["s1"];
            Assert.Equal("working", (string)s["state"]);
            Assert.Equal(NOW, (double)s["t"]);
            Assert.Equal(@"C:\work\proj", (string)s["cwd"]);
            Assert.Empty(Events(st));
        }

        [Fact]
        public void PreToolUse_while_already_working_does_not_rewrite()
        {
            var st = ClaudeHook.Apply(null, "UserPromptSubmit", Data(), NOW);

            Assert.Null(ClaudeHook.Apply(st, "PreToolUse", Data(), NOW + 30));
            Assert.NotNull(ClaudeHook.Apply(st, "PreToolUse", Data(), NOW + 61));  // 1분 넘으면 시각을 새로 적음
        }

        [Fact]
        public void Stop_removes_session_and_adds_one_done_event()
        {
            var st = ClaudeHook.Apply(null, "UserPromptSubmit", Data(), NOW);
            st = ClaudeHook.Apply(st, "Stop", Data(), NOW + 5);

            Assert.False(((JsonObject)st["sessions"]).ContainsKey("s1"));
            var e = Assert.Single(Events(st));
            Assert.Equal("done", (string)e["kind"]);
            Assert.Equal("s1", (string)e["sid"]);

            // 3초 안에 다시 온 Stop 은 알림을 또 만들지 않음
            st = ClaudeHook.Apply(st, "Stop", Data(), NOW + 6);
            Assert.Single(Events(st));
        }

        [Fact]
        public void SessionEnd_removes_session_without_event()
        {
            var st = ClaudeHook.Apply(null, "UserPromptSubmit", Data(), NOW);
            st = ClaudeHook.Apply(st, "SessionEnd", Data(), NOW + 5);

            Assert.Empty((JsonObject)st["sessions"]);
            Assert.Empty(Events(st));
        }

        [Fact]
        public void Notification_adds_waiting_event_except_idle_prompt()
        {
            var d = Data();
            d["notification_type"] = "permission_prompt";
            d["message"] = new string('가', 200);
            var st = ClaudeHook.Apply(null, "Notification", d, NOW);

            var e = Assert.Single(Events(st));
            Assert.Equal("waiting", (string)e["kind"]);
            Assert.Equal(120, ((string)e["message"]).Length);

            var idle = Data();
            idle["notification_type"] = "idle_prompt";
            st = ClaudeHook.Apply(st, "Notification", idle, NOW + 1);
            Assert.Single(Events(st));
        }

        [Fact]
        public void Stale_sessions_are_dropped_and_events_are_capped()
        {
            var st = ClaudeHook.Apply(null, "UserPromptSubmit", Data("old"), NOW);
            for (int i = 0; i < 30; i++)
                st = ClaudeHook.Apply(st, "Stop", Data($"s{i}"), NOW + 10 + i * 5);

            Assert.Equal(20, Events(st).Count);
            Assert.Equal("s29", (string)Events(st).Last()["sid"]);

            st = ClaudeHook.Apply(st, "UserPromptSubmit", Data("new"), NOW + 7 * 3600);
            var sessions = (JsonObject)st["sessions"];
            Assert.False(sessions.ContainsKey("old"));
            Assert.True(sessions.ContainsKey("new"));
        }

        [Fact]
        public void Missing_session_id_and_unknown_event()
        {
            var st = ClaudeHook.Apply(null, "UserPromptSubmit", new JsonObject(), NOW);
            Assert.True(((JsonObject)st["sessions"]).ContainsKey("unknown"));

            Assert.Null(ClaudeHook.Apply(st, "SomethingElse", Data(), NOW));
        }
    }
}

// 설정 파일 읽기 · JSON 도우미 · 토큰 암호화 · 시간 도우미
using System;
using System.IO;
using System.Text.Json.Nodes;
using MySecretary;
using Xunit;

namespace MySecretary.Tests
{
    public class ConfigTests
    {
        [Fact]
        public void ParseLocal_reads_strings_numbers_and_skips_the_rest()
        {
            var d = Cfg.ParseLocal(new[]
            {
                "﻿\"\"\"설명 (settings_local.py 는 올라가지 않음)\"\"\"",
                "",
                "NOTION_EMAIL = \"me@example.com\"   # 내 이메일",
                "NOTION_TODO_DB = ''",
                "WEATHER_PLACE = \"서울\"",
                "WEATHER_LAT = 37.5665",
                "  DEFAULT_SPECIES='rowlet'",
                "# COMMENTED = \"x\"",
                "ESCAPED = \"a\\\"b\"",
            });

            Assert.Equal("me@example.com", d["NOTION_EMAIL"]);
            Assert.Equal("", d["NOTION_TODO_DB"]);
            Assert.Equal("서울", d["WEATHER_PLACE"]);
            Assert.Equal("37.5665", d["WEATHER_LAT"]);
            Assert.Equal("rowlet", d["DEFAULT_SPECIES"]);
            Assert.Equal("a\"b", d["ESCAPED"]);
            Assert.False(d.ContainsKey("COMMENTED"));
            Assert.Equal(6, d.Count);
        }

        [Fact]
        public void Example_settings_file_parses()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "settings_local.example.py")))
                dir = dir.Parent;
            string root = dir?.FullName ?? AppContext.BaseDirectory;
            string example = Path.Combine(root, "settings_local.example.py");
            Assert.True(File.Exists(example), $"예시 설정 파일이 없음: {example}");

            var d = Cfg.ParseLocal(File.ReadAllLines(example));
            Assert.True(d.ContainsKey("NOTION_EMAIL"));
            Assert.True(d.ContainsKey("WEATHER_LAT"));
            Assert.True(d.ContainsKey("DEFAULT_SPECIES"));
        }
    }

    public class JsonHelperTests
    {
        [Fact]
        public void Str_Num_Bool_fall_back_on_missing_or_wrong_type()
        {
            var o = JsonNode.Parse("""{"s":"x","n":3.5,"ns":"4.25","b":true,"o":{"k":1}}""") as JsonObject;

            Assert.Equal("x", J.Str(o, "s"));
            Assert.Equal("{\"k\":1}", J.Str(o, "o"));
            Assert.Equal("d", J.Str(o, "nope", "d"));
            Assert.Equal(3.5, J.Num(o, "n"));
            Assert.Equal(4.25, J.Num(o, "ns"));
            Assert.Equal(7, J.Num(o, "s", 7));
            Assert.True(J.Bool(o, "b", false));
            Assert.True(J.Bool(o, "n", true));
            Assert.Null(J.Str(null, "s"));
            Assert.Empty(J.Arr(o, "nope"));
        }
    }

    public class SecretsTests
    {
        [Fact]
        public void Secret_round_trips_through_dpapi()
        {
            string path = Path.Combine(Path.GetTempPath(), $"my_secretary_test_{Guid.NewGuid():N}", "token.dat");
            try
            {
                Secrets.SaveSecret(path, new JsonObject { ["token"] = "abc", ["n"] = 1 });

                Assert.DoesNotContain("abc", File.ReadAllText(path));  // 평문으로 남지 않음
                var back = Secrets.LoadSecret(path);
                Assert.Equal("abc", J.Str(back, "token"));
                Assert.Equal(1, J.Num(back, "n"));
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path), true);
            }
        }

        [Fact]
        public void LoadSecret_returns_null_for_missing_or_broken_file()
        {
            string path = Path.Combine(Path.GetTempPath(), $"my_secretary_test_{Guid.NewGuid():N}.dat");
            Assert.Null(Secrets.LoadSecret(path));
            File.WriteAllText(path, "not dpapi");
            try { Assert.Null(Secrets.LoadSecret(path)); }
            finally { File.Delete(path); }
        }
    }

    public class TimeHelperTests
    {
        [Fact]
        public void Unix_round_trip_and_date_helpers()
        {
            var d = new DateTime(2026, 12, 11, 9, 30, 0, DateTimeKind.Local);
            Assert.Equal(d, T.FromUnix(T.ToUnix(d)));
            Assert.Equal("2026-12-11", T.Iso(d));
            Assert.Equal(new DateTime(2026, 12, 11), T.ParseDate("2026-12-11T09:30:00+09:00"));
            Assert.Equal("09:30", T.Hm(d));
            Assert.Equal("ab", T.Cut("abc", 2));
            Assert.Equal("", T.Cut(null, 2));
        }
    }
}

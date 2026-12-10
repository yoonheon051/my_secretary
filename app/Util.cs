// 공통 도구: 시간·난수·JSON·DPAPI 암호화 저장·오류 기록
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MySecretary
{
    public static class T
    {
        /// Python time.time() 과 같은 유닉스 시각(초)
        public static double Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

        public static double ToUnix(DateTime local) => new DateTimeOffset(local).ToUnixTimeMilliseconds() / 1000.0;

        public static DateTime FromUnix(double t) => DateTimeOffset.FromUnixTimeMilliseconds((long)(t * 1000)).LocalDateTime;

        public static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public static string TodayIso() => Iso(DateTime.Today);

        public static DateTime ParseDate(string s) => DateTime.ParseExact(s.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// '2026-10-22T14:00:00.000+09:00' → 이 PC 시간대의 시각 (시간대가 없으면 그대로)
        public static DateTime LocalTime(string iso)
            => DateTimeOffset.Parse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal).LocalDateTime;

        public static string Hm(DateTime d) => d.ToString("HH:mm", CultureInfo.InvariantCulture);

        /// 파이썬 문자열 자르기 s[:n]
        public static string Cut(string s, int n) => s == null ? "" : (s.Length <= n ? s : s.Substring(0, n));
    }

    public static class R
    {
        static readonly Random rnd = new();
        public static double Next() => rnd.NextDouble();
        public static double U(double a, double b) => a + (b - a) * rnd.NextDouble();
        public static double U((double, double) r) => U(r.Item1, r.Item2);
        public static T Choice<T>(IList<T> xs) => xs[rnd.Next(xs.Count)];
        public static int Sign() => rnd.Next(2) == 0 ? -1 : 1;
    }

    public static class J
    {
        public static readonly JsonSerializerOptions Opt = new() { WriteIndented = false };

        public static JsonObject ReadFile(string path)
        {
            try
            {
                return JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static string Str(JsonNode n, string key, string def = null)
        {
            try
            {
                var v = n?[key];
                if (v == null) return def;
                if (v is JsonValue jv && jv.TryGetValue<string>(out var s)) return s;
                return v.ToJsonString();
            }
            catch (Exception) { return def; }
        }

        public static double Num(JsonNode n, string key, double def = 0)
        {
            try
            {
                var v = n?[key];
                if (v is JsonValue jv)
                {
                    if (jv.TryGetValue<double>(out var d)) return d;
                    if (jv.TryGetValue<string>(out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
                }
            }
            catch (Exception) { }
            return def;
        }

        public static bool Bool(JsonNode n, string key, bool def)
        {
            try
            {
                var v = n?[key];
                if (v is JsonValue jv && jv.TryGetValue<bool>(out var b)) return b;
            }
            catch (Exception) { }
            return def;
        }

        public static bool Has(JsonNode n, string key) => n is JsonObject o && o.ContainsKey(key) && o[key] != null;

        public static JsonArray Arr(JsonNode n, string key) => n?[key] as JsonArray ?? new JsonArray();

        public static JsonObject Obj(JsonNode n, string key) => n?[key] as JsonObject;

        public static IEnumerable<string> Strings(JsonArray a)
            => a.Select(x => x is JsonValue v && v.TryGetValue<string>(out var s) ? s : x?.ToJsonString()).Where(s => s != null);

        /// 파이썬 json 을 흉내 낸 간단한 생성 (new JsonObject { ... } 보다 짧게)
        public static JsonArray List(IEnumerable<string> xs) => new(xs.Select(x => (JsonNode)JsonValue.Create(x)).ToArray());
    }

    /// 토큰·비밀번호를 Windows DPAPI 로 암호화해 저장·읽기 (Python 판과 같은 형식이라 그대로 읽힘)
    public static class Secrets
    {
        static byte[] Dpapi(byte[] data, bool protect)
            => protect ? ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser)
                       : ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);

        public static void SaveMailCfg(string addr, string password)
            => SaveSecret(Cfg.MAIL_CFG, new JsonObject { ["addr"] = addr, ["password"] = password });

        public static (string addr, string password)? LoadMailCfg()
        {
            var d = LoadSecret(Cfg.MAIL_CFG);
            if (d == null) return null;
            string a = J.Str(d, "addr"), p = J.Str(d, "password");
            if (a == null || p == null) return null;
            return (a, p);
        }

        public static void SaveSecret(string path, JsonObject data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Dpapi(Encoding.UTF8.GetBytes(data.ToJsonString()), true));
        }

        public static JsonObject LoadSecret(string path)
        {
            try
            {
                return JsonNode.Parse(Encoding.UTF8.GetString(Dpapi(File.ReadAllBytes(path), false))) as JsonObject;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    public static class Log
    {
        /// 창 없이 돌아서 오류를 보여 주지 않으니 data\error.log 에 남김
        public static void Error(Exception e)
        {
            try
            {
                Directory.CreateDirectory(Cfg.DATA_DIR);
                File.AppendAllText(Cfg.DataFile("error.log"),
                    $"--- {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{e}\n", new UTF8Encoding(false));
            }
            catch (Exception) { }
        }
    }
}

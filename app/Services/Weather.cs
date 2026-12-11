// 퇴근길 날씨 (Open-Meteo)·공휴일(ICS) 내려받기 (Python 판 mascot/weather.py, holidays.py)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace MySecretary
{
    public static class Weather
    {
        // WMO 날씨 코드 → 한국어 (숫자가 클수록 대체로 궂은 날씨)
        static readonly Dictionary<int, string> WMO_KO = new()
        {
            [0] = "맑음", [1] = "대체로 맑음", [2] = "구름 조금", [3] = "흐림", [45] = "안개", [48] = "짙은 안개",
            [51] = "약한 이슬비", [53] = "이슬비", [55] = "강한 이슬비", [56] = "어는 이슬비", [57] = "어는 이슬비",
            [61] = "약한 비", [63] = "비", [65] = "강한 비", [66] = "어는 비", [67] = "어는 비",
            [71] = "약한 눈", [73] = "눈", [75] = "많은 눈", [77] = "싸락눈",
            [80] = "약한 소나기", [81] = "소나기", [82] = "강한 소나기", [85] = "약한 눈 소나기", [86] = "강한 눈 소나기",
            [95] = "뇌우", [96] = "우박을 동반한 뇌우", [99] = "우박을 동반한 뇌우",
        };

        /// 예보 값 하나. 비어 있으면(null) 예외: 0도로 잘못 알려 주지 않고 '날씨를 받아오지 못했어요'로 (Python 판과 같게)
        static double At(JsonArray a, int i)
            => a[i] is JsonValue v && v.TryGetValue<double>(out var d) ? d : throw new Exception("예보 값이 비어 있음");

        /// 비 올 확률처럼 비어 있으면 0 으로 봐도 되는 값
        static double AtOr0(JsonArray a, int i) => a[i] is JsonValue v && v.TryGetValue<double>(out var d) ? d : 0;

        /// Open-Meteo 응답에서 퇴근길(18~19시) 멘트와 우산 필요 여부
        public static (string msg, bool rain) CommuteWeather(JsonNode data)
        {
            var h = data["hourly"];
            var times = J.Arr(h, "time");
            var idx = Enumerable.Range(0, times.Count)
                .Where(i => Cfg.WEATHER_HOURS.Contains(int.Parse(times[i].GetValue<string>().Substring(11, 2)))).ToList();
            if (idx.Count == 0) throw new Exception("퇴근 시간대 예보 없음");
            var temps = idx.Select(i => At(J.Arr(h, "temperature_2m"), i)).ToList();
            var feels = idx.Select(i => At(J.Arr(h, "apparent_temperature"), i)).ToList();
            var codes = idx.Select(i => (int)At(J.Arr(h, "weather_code"), i)).ToList();
            var probs = idx.Select(i => (int)AtOr0(J.Arr(h, "precipitation_probability"), i)).ToList();
            int code = codes.Max();
            string desc = WMO_KO.TryGetValue(code, out var dsc) ? dsc : "알 수 없음";
            long t0 = (long)Math.Round(temps[0], MidpointRounding.ToEven), t1 = (long)Math.Round(temps[^1], MidpointRounding.ToEven);
            string temp = t0 == t1 ? $"{t0}도" : $"{t0}도에서 {t1}도";
            string msg = $"오늘 퇴근길 날씨는 {desc}, 기온은 {temp}예요.";
            if (feels.Min() <= temps.Min() - 3)
                msg += $"\n바람 때문에 체감은 {(long)Math.Round(feels.Min(), MidpointRounding.ToEven)}도라 쌀쌀해요.";
            int prob = probs.Max();
            bool rain = prob >= 50 || code >= 51;
            if (rain) msg += $"\n비 올 확률 {prob}%, 우산 챙기세요!";
            else if (prob >= 20) msg += $"\n비 올 확률은 {prob}%예요.";
            if (temps.Min() <= 5) msg += "\n따뜻하게 입고 가세요.";
            return (msg, rain);
        }

        /// Open-Meteo 현재 날씨에서 지금 비(눈)가 오는 중인지
        public static bool RainingNow(JsonNode data)
        {
            var cur = data["current"];
            return J.Num(cur, "precipitation", 0) > 0 || J.Num(cur, "weather_code", 0) >= 51;
        }

        public static (string msg, bool rain) FetchCommute() => CommuteWeather(JsonNode.Parse(Http.Get(Cfg.WEATHER_URL)));

        public static bool FetchRain() => RainingNow(JsonNode.Parse(Http.Get(Cfg.RAIN_URL)));
    }

    public static class Holidays
    {
        /// iCal(.ics) 일정 중 accept(제목, 설명) 이 참인 일정이 걸친 날짜들
        public static HashSet<string> IcsDays(string text, Func<string, string, bool> accept)
        {
            var lines = new List<string>();
            foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                if ((raw.StartsWith(" ") || raw.StartsWith("\t")) && lines.Count > 0)
                    lines[^1] += raw.Substring(1);  // 긴 줄은 다음 줄에 이어서 적혀 있음
                else
                    lines.Add(raw);
            }
            var days = new HashSet<string>();
            Dictionary<string, string> ev = null;
            foreach (var line in lines)
            {
                if (line == "BEGIN:VEVENT")
                {
                    ev = new();
                }
                else if (line == "END:VEVENT" && ev != null)
                {
                    string start = ev.GetValueOrDefault("DTSTART", ""), end = ev.GetValueOrDefault("DTEND", "");
                    if (start.Length >= 8 && accept(ev.GetValueOrDefault("SUMMARY", ""), ev.GetValueOrDefault("DESCRIPTION", "")))
                    {
                        var d0 = DateTime.ParseExact(start.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture);
                        var d1 = end.Length >= 8 ? DateTime.ParseExact(end.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture) : d0;
                        if (start.Length == 8 && end.Length == 8)
                            d1 = d1.AddDays(-1) > d0 ? d1.AddDays(-1) : d0;  // 하루 종일 일정의 끝 날짜는 '다음 날'로 적혀 있음
                        for (var d = d0; d <= d1 && (d1 - d0).TotalDays < 400; d = d.AddDays(1))
                            days.Add(T.Iso(d));
                    }
                    ev = null;
                }
                else if (ev != null && line.Contains(':'))
                {
                    int i = line.IndexOf(':');
                    string key = line.Substring(0, i).Split(';')[0], value = line.Substring(i + 1);
                    ev[key] = value.Replace("\\n", "\n").Replace("\\,", ",");
                }
            }
            return days;
        }

        public static HashSet<string> FetchPublic()
            => IcsDays(Http.Get(Cfg.HOLIDAY_ICS), (s, d) => d.StartsWith("공휴일"));
    }
}

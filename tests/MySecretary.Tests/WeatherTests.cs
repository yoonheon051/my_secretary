// 퇴근길 날씨 멘트 만들기 (Open-Meteo 응답 → 말풍선 글)
using System;
using System.Text.Json.Nodes;
using MySecretary;
using Xunit;

namespace MySecretary.Tests
{
    public class WeatherTests
    {
        static JsonNode Forecast(string temp18, string temp19, string prob18 = "10", string code = "3") => JsonNode.Parse($$"""
            {"hourly": {
              "time": ["2026-12-11T17:00", "2026-12-11T18:00", "2026-12-11T19:00"],
              "temperature_2m": [9, {{temp18}}, {{temp19}}],
              "apparent_temperature": [8, 7, 6],
              "weather_code": [0, {{code}}, {{code}}],
              "precipitation_probability": [0, {{prob18}}, 0]
            } }
            """);

        [Fact]
        public void Commute_message_uses_evening_hours()
        {
            var (msg, rain) = Weather.CommuteWeather(Forecast("8", "6"));

            Assert.StartsWith("오늘 퇴근길 날씨는 흐림, 기온은 8도에서 6도예요.", msg);
            Assert.False(rain);
        }

        [Fact]
        public void Rain_when_probability_high_and_missing_probability_counts_as_zero()
        {
            var (msg, rain) = Weather.CommuteWeather(Forecast("8", "8", prob18: "70"));
            Assert.True(rain);
            Assert.Contains("우산 챙기세요", msg);

            var (_, rain2) = Weather.CommuteWeather(Forecast("8", "8", prob18: "null"));
            Assert.False(rain2);
        }

        [Fact]
        public void Missing_temperature_is_an_error_not_zero_degrees()
        {
            Assert.ThrowsAny<Exception>(() => Weather.CommuteWeather(Forecast("null", "6")));
        }
    }
}

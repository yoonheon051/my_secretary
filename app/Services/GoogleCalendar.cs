// Google 캘린더 연결과 일정 읽기·쓰기 (Python 판 mascot/google_calendar.py)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace MySecretary
{
    /// 일정 한 개 (Google·Notion 같은 모양)
    public class CalEvent
    {
        public string Id, Summary, Start, End, Source = "google", Status, Url;
        public bool AllDay, Mine;
    }

    /// Google Calendar API. 처음 한 번 브라우저에서 허용하면 토큰을 암호화해 저장해 두고 계속 씀.
    /// 네트워크를 쓰는 메서드는 오래 걸릴 수 있으니 스레드에서 부를 것
    public class GoogleCalendar
    {
        JsonObject token;
        readonly object lk = new();

        public GoogleCalendar()
        {
            token = Secrets.LoadSecret(Cfg.GCAL_TOKEN) ?? new JsonObject();
        }

        public static bool HasClient() => File.Exists(Cfg.GCAL_CLIENT);

        public bool Connected => !string.IsNullOrEmpty(J.Str(token, "refresh_token"));

        static JsonObject Client()
        {
            var d = J.ReadFile(Cfg.GCAL_CLIENT) ?? throw new Exception("client_secret.json 을 읽지 못했어요");
            return (d["installed"] as JsonObject) ?? (d["web"] as JsonObject) ?? d;
        }

        static JsonObject PostForm(string url, Dictionary<string, string> data)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(Http.Form(data), Encoding.UTF8, "application/x-www-form-urlencoded"),
            };
            return JsonNode.Parse(Http.Send(req)) as JsonObject;
        }

        void Save(JsonObject tok)
        {
            token = new JsonObject
            {
                ["refresh_token"] = J.Str(tok, "refresh_token") ?? J.Str(token, "refresh_token"),
                ["access_token"] = J.Str(tok, "access_token"),
                ["expires"] = T.Now() + J.Num(tok, "expires_in", 3600) - 60,
            };
            Secrets.SaveSecret(Cfg.GCAL_TOKEN, token);
        }

        static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        /// 브라우저로 Google 로그인·허용 → 이 PC의 임시 주소(127.0.0.1)로 돌아온 코드를 토큰으로 바꿈 (PKCE)
        public void Authorize(double timeout = 300)
        {
            var c = Client();
            string verifier = B64Url(RandomNumberGenerator.GetBytes(64));
            string challenge = B64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            string state = B64Url(RandomNumberGenerator.GetBytes(16));
            using var server = new LoopbackServer(0, false);
            string redirect = $"http://127.0.0.1:{server.Port}";
            string url = (J.Str(c, "auth_uri") ?? "https://accounts.google.com/o/oauth2/auth") + "?" + Http.Query(new Dictionary<string, string>
            {
                ["client_id"] = J.Str(c, "client_id"), ["redirect_uri"] = redirect, ["response_type"] = "code", ["scope"] = Cfg.GCAL_SCOPE,
                ["access_type"] = "offline", ["prompt"] = "consent", ["state"] = state,
                ["code_challenge"] = challenge, ["code_challenge_method"] = "S256",
            });
            Win32.OpenUrl(url);
            var got = server.Wait(null, timeout, g => g.ContainsKey("code") && g.GetValueOrDefault("state") == state
                ? "Google 캘린더 연결 완료! 이 창은 닫아도 돼요." : "연결하지 못했어요. 앱을 확인해 주세요.") ?? new();
            if (got.TryGetValue("error", out var err))
                throw new Exception($"Google 이 거절했어요: {err}");
            if (!got.ContainsKey("code") || got.GetValueOrDefault("state") != state)
                throw new Exception("시간 안에 허용하지 않았어요");
            var tok = PostForm(J.Str(c, "token_uri") ?? "https://oauth2.googleapis.com/token", new()
            {
                ["code"] = got["code"], ["client_id"] = J.Str(c, "client_id"), ["client_secret"] = J.Str(c, "client_secret") ?? "",
                ["redirect_uri"] = redirect, ["grant_type"] = "authorization_code", ["code_verifier"] = verifier,
            });
            lock (lk) Save(tok);
        }

        string AccessToken(bool force = false)
        {
            lock (lk)
            {
                if (force || T.Now() >= J.Num(token, "expires", 0))
                {
                    var c = Client();
                    var tok = PostForm(J.Str(c, "token_uri") ?? "https://oauth2.googleapis.com/token", new()
                    {
                        ["client_id"] = J.Str(c, "client_id"), ["client_secret"] = J.Str(c, "client_secret") ?? "",
                        ["refresh_token"] = J.Str(token, "refresh_token"), ["grant_type"] = "refresh_token",
                    });
                    Save(tok);
                }
                return J.Str(token, "access_token");
            }
        }

        JsonObject Call(HttpMethod method, string url, Dictionary<string, string> prms = null, JsonNode body = null)
        {
            if (prms != null) url += "?" + Http.Query(prms);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var req = new HttpRequestMessage(method, url);
                req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", AccessToken(attempt == 1));
                if (body != null) req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
                try
                {
                    string raw = Http.Send(req);
                    return string.IsNullOrWhiteSpace(raw) ? new JsonObject() : JsonNode.Parse(raw) as JsonObject;
                }
                catch (HttpError e)
                {
                    if (e.Code == 401 && attempt == 0) continue;  // 토큰이 만료됐으면 새로 받아서 한 번 더
                    throw new Exception($"Google Calendar API 오류 {e.Code}: {T.Cut(e.Body, 300)}");
                }
            }
            return new JsonObject();
        }

        static string Rfc3339(DateTime d) => $"{T.Iso(d)}T00:00:00+09:00";

        /// 제목에 keyword 가 들어간 일정이 걸친 날짜들 (오늘 기준 back 일 전 ~ ahead 일 뒤)
        public HashSet<string> FindDays(string keyword = "연차", int back = 120, int ahead = 60)
        {
            var today = DateTime.Today;
            var prms = new Dictionary<string, string>
            {
                ["timeMin"] = Rfc3339(today.AddDays(-back)), ["timeMax"] = Rfc3339(today.AddDays(ahead)),
                ["q"] = keyword, ["singleEvents"] = "true", ["maxResults"] = "250", ["orderBy"] = "startTime",
            };
            var days = new HashSet<string>();
            for (int page = 0; page < 5; page++)  // 쪽 나눔
            {
                var res = Call(HttpMethod.Get, Cfg.GCAL_EVENTS, prms);
                foreach (var ev in J.Arr(res, "items"))
                {
                    if (!(J.Str(ev, "summary") ?? "").Contains(keyword)) continue;
                    var s = J.Obj(ev, "start");
                    var e = J.Obj(ev, "end");
                    DateTime d0, d1;
                    if (J.Has(s, "date"))  // 하루 종일 (끝 날짜는 다음 날로 적혀 있음)
                    {
                        d0 = T.ParseDate(J.Str(s, "date"));
                        d1 = T.ParseDate(J.Str(e, "date") ?? J.Str(s, "date")).AddDays(-1);
                    }
                    else
                    {
                        d0 = T.ParseDate(J.Str(s, "dateTime") ?? "");
                        d1 = T.ParseDate(J.Str(e, "dateTime") ?? J.Str(s, "dateTime") ?? "");
                    }
                    for (var d = d0; d <= (d1 > d0 ? d1 : d0); d = d.AddDays(1))
                        days.Add(T.Iso(d));
                }
                string next = J.Str(res, "nextPageToken");
                if (string.IsNullOrEmpty(next)) break;
                prms["pageToken"] = next;
            }
            return days;
        }

        /// 오늘부터 days 일 동안의 일정 (시간 순)
        public List<CalEvent> ListEvents(int days = 14)
        {
            var today = DateTime.Today;
            var prms = new Dictionary<string, string>
            {
                ["timeMin"] = Rfc3339(today), ["timeMax"] = Rfc3339(today.AddDays(days)),
                ["singleEvents"] = "true", ["orderBy"] = "startTime", ["maxResults"] = "250",
            };
            var outl = new List<CalEvent>();
            var res = Call(HttpMethod.Get, Cfg.GCAL_EVENTS, prms);
            foreach (var ev in J.Arr(res, "items"))
            {
                var s = J.Obj(ev, "start");
                var e = J.Obj(ev, "end");
                outl.Add(new CalEvent
                {
                    Id = J.Str(ev, "id"), Summary = J.Str(ev, "summary") ?? "(제목 없음)", AllDay = J.Has(s, "date"),
                    Start = J.Str(s, "date") ?? J.Str(s, "dateTime") ?? "", End = J.Str(e, "date") ?? J.Str(e, "dateTime") ?? "",
                    Source = "google",
                });
            }
            return outl;
        }

        public string DeleteEvent(string eventId)
        {
            Call(HttpMethod.Delete, $"{Cfg.GCAL_EVENTS}/{Uri.EscapeDataString(eventId)}");
            return eventId;
        }

        /// day~endDay 일정. start(시각)가 null 이면 하루 종일(종료일 포함)
        public JsonObject InsertEvent(string title, DateTime day, DateTime? endDay = null, TimeSpan? start = null, TimeSpan? end = null, string details = "")
        {
            var ed = endDay ?? day;
            JsonObject s, e;
            if (start == null)
            {
                s = new JsonObject { ["date"] = T.Iso(day) };
                e = new JsonObject { ["date"] = T.Iso(ed.AddDays(1)) };
            }
            else
            {
                var st = day.Date + start.Value;
                var en = end != null ? ed.Date + end.Value : st.AddHours(1);
                if (en <= st && ed == day) en = en.AddDays(1);  // 같은 날인데 끝 시각이 더 이르면 다음 날 새벽까지
                s = new JsonObject { ["dateTime"] = st.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), ["timeZone"] = "Asia/Seoul" };
                e = new JsonObject { ["dateTime"] = en.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), ["timeZone"] = "Asia/Seoul" };
            }
            var body = new JsonObject { ["summary"] = title, ["start"] = s, ["end"] = e };
            if (!string.IsNullOrEmpty(details)) body["description"] = details;
            return Call(HttpMethod.Post, Cfg.GCAL_EVENTS, body: body);
        }

        public void Disconnect()
        {
            string tok = J.Str(token, "refresh_token");
            if (!string.IsNullOrEmpty(tok))
            {
                try { PostForm("https://oauth2.googleapis.com/revoke", new() { ["token"] = tok }); }  // Google 쪽 허용도 취소
                catch (Exception) { }
            }
            token = new JsonObject();
            try { File.Delete(Cfg.GCAL_TOKEN); } catch (Exception) { }
        }
    }
}

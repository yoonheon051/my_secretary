// Notion 연결과 일정·할 일·일일 보고 읽기·쓰기 (Python 판 mascot/notion.py)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;

namespace MySecretary
{
    public class Todo
    {
        public string Id, Title, Due, Status, Category, Url;  // Due: 'YYYY-MM-DD' 또는 null
    }

    public class TodoPlan
    {
        public List<(string id, string title, DateTime? due, string cat)> Update = new();
        public List<(string title, DateTime? due, string cat)> Add = new();
        public List<string> Delete = new();
        public List<string> Done = new();
        public int Count => Update.Count + Add.Count + Delete.Count + Done.Count;
    }

    public class ReportLine
    {
        public string Id, Text;
    }

    public class ReportData
    {
        public bool Exists;
        public string Url, Status, Page;
        public List<ReportLine>[] Sections = { new(), new(), new() };
        public string[] Heads = new string[3];
        public List<string> Carry;
    }

    public class ReportToday
    {
        public bool Exists, Done;
        public string Url, Id;
    }

    public class DayWrap
    {
        public List<string> Done;
        public List<Todo> Todos;
        public ReportToday Report;
    }

    /// Notion API (OAuth). 브라우저에서 한 번 허용하면 토큰을 암호화해 저장. 네트워크 메서드는 스레드에서 부를 것
    public class NotionClient
    {
        JsonObject token;
        readonly object lk = new();

        public static readonly string[] REPORT_SECTIONS = { "1. 금일 업무 진행 현황", "2. 익일 업무 계획", "3. 종합 의견 및 건의" };

        public NotionClient()
        {
            token = Secrets.LoadSecret(Cfg.NOTION_TOKEN) ?? new JsonObject();
        }

        public bool Connected => !string.IsNullOrEmpty(J.Str(token, "access_token"));

        public static JsonObject ClientInfo() => Secrets.LoadSecret(Cfg.NOTION_CLIENT) ?? new JsonObject();

        public static void SaveClient(string id, string secret)
            => Secrets.SaveSecret(Cfg.NOTION_CLIENT, new JsonObject { ["client_id"] = id, ["client_secret"] = secret });

        void TokenRequest(JsonObject body)
        {
            var c = ClientInfo();
            string basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{J.Str(c, "client_id")}:{J.Str(c, "client_secret")}"));
            var req = new HttpRequestMessage(HttpMethod.Post, $"{Cfg.NOTION_API}/oauth/token")
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", basic);
            req.Headers.Add("Notion-Version", Cfg.NOTION_VERSION);
            JsonObject tok;
            try
            {
                tok = JsonNode.Parse(Http.Send(req)) as JsonObject;
            }
            catch (HttpError e)
            {
                throw new Exception($"Notion 토큰 오류 {e.Code}: {T.Cut(e.Body, 200)}");
            }
            var nt = new JsonObject
            {
                ["access_token"] = J.Str(tok, "access_token"),
                ["refresh_token"] = J.Str(tok, "refresh_token") ?? J.Str(token, "refresh_token"),
                ["expires"] = J.Has(tok, "expires_in") ? T.Now() + J.Num(tok, "expires_in") - 60 : null,
                ["workspace"] = J.Str(tok, "workspace_name") ?? "",
                ["bot_id"] = J.Str(tok, "bot_id") ?? "",
            };
            token = nt;
            Secrets.SaveSecret(Cfg.NOTION_TOKEN, token);
        }

        /// 브라우저로 Notion 허용 → localhost:8742/notion 으로 돌아온 코드를 토큰으로 바꿈
        public void Authorize(double timeout = 300)
        {
            var c = ClientInfo();
            string state = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
            // 브라우저가 localhost 를 IPv4(127.0.0.1)나 IPv6(::1) 어느 쪽으로 찾아와도 받도록 둘 다 엶 (이 PC 안에서만)
            using var server = new LoopbackServer(Cfg.NOTION_PORT, true);
            string url = $"{Cfg.NOTION_API}/oauth/authorize?" + Http.Query(new Dictionary<string, string>
            {
                ["client_id"] = J.Str(c, "client_id"), ["response_type"] = "code", ["owner"] = "user",
                ["redirect_uri"] = Cfg.NOTION_REDIRECT, ["state"] = state,
            });
            Win32.OpenUrl(url);
            var got = server.Wait("/notion", timeout, g => g.ContainsKey("code") && g.GetValueOrDefault("state") == state
                ? "Notion 연결 완료! 이 창은 닫아도 돼요." : "연결하지 못했어요. 앱을 확인해 주세요.") ?? new();
            if (got.TryGetValue("error", out var err))
                throw new Exception($"Notion 이 거절했어요: {err}");
            if (!got.ContainsKey("code") || got.GetValueOrDefault("state") != state)
                throw new Exception("시간 안에 허용하지 않았어요");
            lock (lk)
                TokenRequest(new JsonObject { ["grant_type"] = "authorization_code", ["code"] = got["code"], ["redirect_uri"] = Cfg.NOTION_REDIRECT });
        }

        public JsonObject Call(string method, string path, JsonNode body = null)
        {
            string access;
            lock (lk)
            {
                double exp = J.Num(token, "expires", 0);
                if (exp > 0 && T.Now() >= exp && !string.IsNullOrEmpty(J.Str(token, "refresh_token")))
                    TokenRequest(new JsonObject { ["grant_type"] = "refresh_token", ["refresh_token"] = J.Str(token, "refresh_token") });
                access = J.Str(token, "access_token");
            }
            var req = new HttpRequestMessage(new HttpMethod(method), $"{Cfg.NOTION_API}{path}");
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", access);
            req.Headers.Add("Notion-Version", Cfg.NOTION_VERSION);
            if (body != null)
                req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            try
            {
                return JsonNode.Parse(Http.Send(req)) as JsonObject;
            }
            catch (HttpError e)
            {
                throw new Exception($"Notion API 오류 {e.Code}: {T.Cut(e.Body, 200)}");
            }
        }

        /// 연결 확인: 볼 수 있는 데이터베이스 이름들
        public (string workspace, List<string> databases) Check()
        {
            var res = Call("POST", "/search", new JsonObject
            {
                ["filter"] = new JsonObject { ["property"] = "object", ["value"] = "database" },
                ["page_size"] = 50,
            });
            var names = new List<string>();
            foreach (var db in J.Arr(res, "results"))
            {
                string t = string.Concat(J.Arr(db, "title").Select(x => J.Str(x, "plain_text") ?? ""));
                names.Add(t.Length > 0 ? t : "(제목 없음)");
            }
            return (J.Str(token, "workspace") ?? "", names);
        }

        // --- TODO · 일정/일일업무 데이터베이스 ---
        /// NOTION_EMAIL 의 Notion 사용자 ID (한 번 찾으면 저장)
        public string Me()
        {
            if (!string.IsNullOrEmpty(J.Str(token, "me"))) return J.Str(token, "me");
            string cursor = null;
            for (int i = 0; i < 10; i++)
            {
                var res = Call("GET", "/users?page_size=100" + (cursor != null ? $"&start_cursor={cursor}" : ""));
                foreach (var u in J.Arr(res, "results"))
                {
                    string email = J.Str(J.Obj(u, "person"), "email") ?? "";
                    if (string.Equals(email, Cfg.NOTION_EMAIL, StringComparison.OrdinalIgnoreCase))
                    {
                        lock (lk)
                        {
                            token["me"] = J.Str(u, "id");
                            Secrets.SaveSecret(Cfg.NOTION_TOKEN, token);
                        }
                        return J.Str(u, "id");
                    }
                }
                if (!J.Bool(res, "has_more", false)) break;
                cursor = J.Str(res, "next_cursor");
            }
            throw new Exception($"Notion 에서 {Cfg.NOTION_EMAIL} 사용자를 찾지 못했어요");
        }

        public List<JsonObject> Query(string db, JsonNode filt = null, JsonNode sorts = null, int limit = 300)
        {
            var outl = new List<JsonObject>();
            string cursor = null;
            while (outl.Count < limit)
            {
                var body = new JsonObject { ["page_size"] = 100 };
                if (filt != null) body["filter"] = filt.DeepClone();
                if (sorts != null) body["sorts"] = sorts.DeepClone();
                if (cursor != null) body["start_cursor"] = cursor;
                var res = Call("POST", $"/databases/{db}/query", body);
                outl.AddRange(J.Arr(res, "results").OfType<JsonObject>());
                if (!J.Bool(res, "has_more", false)) break;
                cursor = J.Str(res, "next_cursor");
            }
            return outl;
        }

        static string Text(JsonNode props, string name)
        {
            var p = props?[name];
            string type = J.Str(p, "type") ?? "title";
            return string.Concat((p?[type] as JsonArray ?? new JsonArray()).Select(t => J.Str(t, "plain_text") ?? "")).Trim();
        }

        static (string start, string end) Date(JsonNode props, string name)
        {
            var d = props?[name]?["date"];
            return (J.Str(d, "start"), J.Str(d, "end"));
        }

        static string Choice(JsonNode props, string name)
        {
            var p = props?[name];
            string type = J.Str(p, "type") ?? "";
            return p?[type] is JsonObject v ? J.Str(v, "name") ?? "" : "";
        }

        static string Iso(DateTime day, TimeSpan? t = null)
            => t == null ? T.Iso(day) : (day.Date + t.Value).ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "+09:00";

        static JsonObject F(string prop, string kind, string op, JsonNode value)
            => new() { ["property"] = prop, [kind] = new JsonObject { [op] = value } };

        static JsonObject And(params JsonNode[] xs) => new() { ["and"] = new JsonArray(xs) };

        static JsonArray Rich(string text) => new(new JsonObject { ["type"] = "text", ["text"] = new JsonObject { ["content"] = text } });

        /// 담당자가 나이고 완료가 아닌 TODO (기한 순)
        public List<Todo> MyTodos()
        {
            var pages = Query(Cfg.NOTION_TODO_DB, And(
                F("담당자", "people", "contains", Me()),
                F("상태", "status", "does_not_equal", "완료")),
                new JsonArray(new JsonObject { ["property"] = "기한", ["direction"] = "ascending" }));
            var todos = new List<Todo>();
            foreach (var pg in pages)
            {
                var pr = pg["properties"];
                var (due, _) = Date(pr, "기한");
                string title = Text(pr, "할 일");
                todos.Add(new Todo
                {
                    Id = J.Str(pg, "id"), Title = title.Length > 0 ? title : "(제목 없음)", Due = due != null ? T.Cut(due, 10) : null,
                    Status = Choice(pr, "상태"), Category = Choice(pr, "분류"), Url = J.Str(pg, "url"),
                });
            }
            return todos;
        }

        /// 오늘 완료로 바꾼 내 TODO 제목들 (오늘 수정됐고 상태가 '완료')
        public List<string> MyDoneToday()
        {
            var pages = Query(Cfg.NOTION_TODO_DB, And(
                F("담당자", "people", "contains", Me()),
                F("상태", "status", "equals", "완료"),
                new JsonObject { ["timestamp"] = "last_edited_time", ["last_edited_time"] = new JsonObject { ["on_or_after"] = T.TodayIso() } }),
                limit: 50);
            return pages.Select(pg => Text(pg["properties"], "할 일") is string t && t.Length > 0 ? t : "(제목 없음)").ToList();
        }

        /// 퇴근 전 마무리: 오늘 끝낸 할 일, 남은 할 일, 일일 업무 상태
        public DayWrap DayWrapInfo() => new() { Done = MyDoneToday(), Todos = MyTodos(), Report = MyReportToday() };

        public string CompleteTodo(string pageId)
        {
            Call("PATCH", $"/pages/{pageId}", new JsonObject
            {
                ["properties"] = new JsonObject { ["상태"] = new JsonObject { ["status"] = new JsonObject { ["name"] = "완료" } } },
            });
            return pageId;
        }

        public JsonObject AddTodo(string title, DateTime? due = null, string category = null)
        {
            var props = new JsonObject
            {
                ["할 일"] = new JsonObject { ["title"] = new JsonArray(new JsonObject { ["text"] = new JsonObject { ["content"] = title } }) },
                ["담당자"] = new JsonObject { ["people"] = new JsonArray(new JsonObject { ["id"] = Me() }) },
                ["상태"] = new JsonObject { ["status"] = new JsonObject { ["name"] = "시작 전" } },
            };
            if (due != null) props["기한"] = new JsonObject { ["date"] = new JsonObject { ["start"] = T.Iso(due.Value) } };
            if (!string.IsNullOrEmpty(category)) props["분류"] = new JsonObject { ["select"] = new JsonObject { ["name"] = category } };
            return Call("POST", "/pages", new JsonObject { ["parent"] = new JsonObject { ["database_id"] = Cfg.NOTION_TODO_DB }, ["properties"] = props });
        }

        /// 표에서 고친 할 일 반영. 지울 때는 Notion 휴지통으로 보냄 (되살릴 수 있음)
        public (string summary, int done) SaveTodos(TodoPlan plan)
        {
            foreach (var (pid, title, due, cat) in plan.Update)
            {
                var props = new JsonObject
                {
                    ["할 일"] = new JsonObject { ["title"] = new JsonArray(new JsonObject { ["text"] = new JsonObject { ["content"] = title } }) },
                    ["기한"] = new JsonObject { ["date"] = due != null ? new JsonObject { ["start"] = T.Iso(due.Value) } : null },
                    ["분류"] = new JsonObject { ["select"] = cat != null ? new JsonObject { ["name"] = cat } : null },
                };
                Call("PATCH", $"/pages/{pid}", new JsonObject { ["properties"] = props });
            }
            foreach (var (title, due, cat) in plan.Add)
                AddTodo(title, due, cat);
            foreach (var pid in plan.Done)
                CompleteTodo(pid);
            foreach (var pid in plan.Delete)
                Call("PATCH", $"/pages/{pid}", new JsonObject { ["archived"] = true });
            var bits = new List<string>();
            if (plan.Update.Count > 0) bits.Add($"수정 {plan.Update.Count}개");
            if (plan.Add.Count > 0) bits.Add($"추가 {plan.Add.Count}개");
            if (plan.Done.Count > 0) bits.Add($"완료 {plan.Done.Count}개");
            if (plan.Delete.Count > 0) bits.Add($"삭제 {plan.Delete.Count}개");
            return (bits.Count > 0 ? string.Join(", ", bits) : "바뀐 게 없어요", plan.Done.Count);
        }

        /// 일정/일일업무 DB 에서 유형이 kind 이고 [d0, d1) 와 겹치는 항목. Google 일정과 같은 모양으로
        List<CalEvent> CalItems(string kind, DateTime d0, DateTime d1, bool mineOnly = false)
        {
            var filt = new List<JsonNode>
            {
                F("유형", "select", "equals", kind),
                F("Date", "date", "on_or_after", T.Iso(d0.AddDays(-31))),
                F("Date", "date", "before", T.Iso(d1)),
            };
            string me = Me();
            if (mineOnly) filt.Add(F("작성자", "people", "contains", me));
            var outl = new List<CalEvent>();
            foreach (var pg in Query(Cfg.NOTION_CAL_DB, And(filt.ToArray()), new JsonArray(new JsonObject { ["property"] = "Date", ["direction"] = "ascending" })))
            {
                var pr = pg["properties"];
                var (s, e) = Date(pr, "Date");
                if (string.IsNullOrEmpty(s)) continue;
                bool allDay = s.Length == 10;
                DateTime lastDay;
                if (allDay)  // Google 처럼 하루 종일 일정의 끝은 '다음 날'로
                {
                    var last = T.ParseDate(e ?? s);
                    e = T.Iso(last.AddDays(1));
                    lastDay = last;
                }
                else
                {
                    e ??= s;
                    lastDay = T.ParseDate(e);
                }
                if (lastDay < d0) continue;
                var writers = J.Arr(pr?["작성자"], "people").Select(p => J.Str(p, "id")).ToList();
                string name = Text(pr, "Name");
                outl.Add(new CalEvent
                {
                    Id = J.Str(pg, "id"), Summary = name.Length > 0 ? name : "(제목 없음)", AllDay = allDay,
                    Start = s, End = e, Source = "notion", Mine = writers.Contains(me),
                    Status = Choice(pr, "Status"), Url = J.Str(pg, "url"),
                });
            }
            return outl;
        }

        public List<CalEvent> TeamEvents(DateTime d0, DateTime d1) => CalItems("일정", d0, d1);

        public HashSet<string> MyVacationDays(int back = 120, int ahead = 60)
        {
            var today = DateTime.Today;
            var days = new HashSet<string>();
            foreach (var ev in CalItems("휴가", today.AddDays(-back), today.AddDays(ahead), mineOnly: true))
            {
                var d = T.ParseDate(ev.Start);
                var last = T.ParseDate(ev.End).AddDays(ev.AllDay ? -1 : 0);
                for (; d <= last; d = d.AddDays(1))
                    days.Add(T.Iso(d));
            }
            return days;
        }

        /// 오늘 내 일일보고
        public ReportToday MyReportToday()
        {
            var today = DateTime.Today;
            var items = CalItems("일일보고", today, today.AddDays(1), mineOnly: true)
                .Where(it => T.Cut(it.Start, 10) == T.Iso(today)).ToList();
            if (items.Count == 0) return new ReportToday();
            var it = items[0];
            return new ReportToday { Exists = true, Done = it.Status == "Done", Url = it.Url, Id = it.Id };
        }

        /// 오늘 내 일일보고의 Status 를 name (Done / In progress) 으로
        public (string url, string section) SetReportStatus(string name)
        {
            var rep = MyReportToday();
            if (!rep.Exists) throw new Exception("오늘 일일 업무 칸이 아직 없어요");
            Call("PATCH", $"/pages/{rep.Id}", new JsonObject
            {
                ["properties"] = new JsonObject { ["Status"] = new JsonObject { ["status"] = new JsonObject { ["name"] = name } } },
            });
            return (rep.Url, name == "Done" ? "마감했어요" : "마감을 취소했어요");
        }

        /// 18:30 자동 마감: texts(창에 쓰던 글)가 있으면 먼저 저장하고, 아직 Done 이 아니면 Done 으로. 'closed' / 'skip'
        public string AutoCloseReport(List<string>[] texts = null)
        {
            var rep = MyReportToday();
            if (!rep.Exists || rep.Done) return "skip";
            if (texts != null) SaveReport(texts);
            SetReportStatus("Done");
            return "closed";
        }

        /// 오늘 일일보고의 칸별 글머리 목록
        public ReportData ReadReport()
        {
            var rep = MyReportToday();
            if (!rep.Exists) return new ReportData { Exists = false };
            string pid = rep.Id;
            var (sections, heads) = ReportSections(pid);
            string status = Choice(Call("GET", $"/pages/{pid}")["properties"], "Status");
            var outd = new ReportData { Exists = true, Url = rep.Url, Status = status, Sections = sections, Heads = heads, Page = pid };
            if (!sections[0].Any(b => b.Text.Length > 0))  // 오늘 1번 칸이 비었으면 지난 일일 업무의 '익일 업무 계획'을 가져옴
                outd.Carry = PrevPlan();
            return outd;
        }

        List<JsonObject> Children(string pid)
        {
            var blocks = new List<JsonObject>();
            string cursor = null;
            while (true)
            {
                var res = Call("GET", $"/blocks/{pid}/children?page_size=100" + (cursor != null ? $"&start_cursor={cursor}" : ""));
                blocks.AddRange(J.Arr(res, "results").OfType<JsonObject>());
                if (!J.Bool(res, "has_more", false)) break;
                cursor = J.Str(res, "next_cursor");
            }
            return blocks;
        }

        static string Plain(JsonNode b)
            => string.Concat(J.Arr(b?[J.Str(b, "type") ?? ""], "rich_text").Select(t => J.Str(t, "plain_text") ?? ""));

        (List<ReportLine>[] sections, string[] heads) ReportSections(string pid)
        {
            var sections = new[] { new List<ReportLine>(), new List<ReportLine>(), new List<ReportLine>() };
            var heads = new string[3];
            int? cur = null;
            foreach (var b in Children(pid))
            {
                string type = J.Str(b, "type");
                string text = Plain(b);
                if (type == "heading_2")
                {
                    string head = T.Cut(text.Trim(), 1);
                    cur = head is "1" or "2" or "3" ? int.Parse(head) - 1 : null;
                    if (cur != null) heads[cur.Value] = J.Str(b, "id");
                }
                else if (type == "bulleted_list_item" && cur != null)
                {
                    sections[cur.Value].Add(new ReportLine { Id = J.Str(b, "id"), Text = text.Trim() });
                }
            }
            return (sections, heads);
        }

        /// 오늘 이전 가장 최근 내 일일 업무의 '2. 익일 업무 계획' 줄 목록 (없으면 빈 목록)
        public List<string> PrevPlan()
        {
            var today = DateTime.Today;
            var items = CalItems("일일보고", today.AddDays(-14), today, mineOnly: true)
                .Where(it => string.CompareOrdinal(T.Cut(it.Start, 10), T.Iso(today)) < 0)
                .OrderByDescending(it => it.Start, StringComparer.Ordinal);
            foreach (var it in items)
            {
                var lines = ReportSections(it.Id).sections[1].Where(b => b.Text.Length > 0).Select(b => b.Text).ToList();
                if (lines.Count > 0) return lines;
            }
            return new List<string>();
        }

        static JsonObject Bullet(string text) => new()
        {
            ["object"] = "block", ["type"] = "bulleted_list_item",
            ["bulleted_list_item"] = new JsonObject { ["rich_text"] = Rich(text) },
        };

        /// 메모장에서 고친 내용(칸별 줄 목록 texts[0..2])을 Notion 과 맞춤: 바뀐 줄 수정, 늘어난 줄 추가, 줄어든 줄 삭제
        public (string url, string section) SaveReport(List<string>[] texts)
        {
            var cur = ReadReport();
            if (!cur.Exists) throw new Exception("오늘 일일 업무 칸이 아직 없어요");
            int changed = 0;
            for (int s = 0; s < 3; s++)
            {
                var old = cur.Sections[s];
                var nw = texts[s];
                for (int i = 0; i < Math.Min(old.Count, nw.Count); i++)
                {
                    if (old[i].Text != nw[i])
                    {
                        UpdateReportLine(old[i].Id, nw[i]);
                        changed++;
                    }
                }
                if (nw.Count > old.Count)
                {
                    string after = old.Count > 0 ? old[^1].Id : cur.Heads[s];
                    var rows = new JsonArray(nw.Skip(old.Count).Select(t => (JsonNode)Bullet(t)).ToArray());
                    Call("PATCH", $"/blocks/{cur.Page}/children", new JsonObject { ["after"] = after, ["children"] = rows });
                    changed += rows.Count;
                }
                else if (nw.Count < old.Count)
                {
                    var rest = old.Skip(nw.Count).ToList();
                    for (int k = 0; k < rest.Count; k++)
                    {
                        var b = rest[k];
                        if (k == 0 && nw.Count == 0)  // 칸이 통째로 비면 템플릿처럼 빈 글머리 하나는 남김
                        {
                            if (b.Text.Length == 0) continue;
                            DeleteReportLine(b.Id, true);
                        }
                        else
                        {
                            DeleteReportLine(b.Id);
                        }
                        changed++;
                    }
                }
            }
            return (cur.Url, changed > 0 ? $"저장했어요 (바뀐 줄 {changed}개)" : "바뀐 게 없어요");
        }

        public void UpdateReportLine(string blockId, string text)
            => Call("PATCH", $"/blocks/{blockId}", new JsonObject { ["bulleted_list_item"] = new JsonObject { ["rich_text"] = Rich(text) } });

        /// 줄을 지움. 그 칸의 마지막 줄이면 템플릿처럼 빈 글머리 하나를 남김
        public void DeleteReportLine(string blockId, bool keepEmpty = false)
        {
            if (keepEmpty)
                Call("PATCH", $"/blocks/{blockId}", new JsonObject { ["bulleted_list_item"] = new JsonObject { ["rich_text"] = new JsonArray() } });
            else
                Call("DELETE", $"/blocks/{blockId}");
        }

        public (string summary, string url) AddTeamEvent(string title, DateTime d0, DateTime? d1 = null, TimeSpan? t0 = null, TimeSpan? t1 = null, string memo = "")
        {
            var de = d1 ?? d0;
            var dateV = new JsonObject { ["start"] = Iso(d0, t0) };
            if (t0 == null)
            {
                if (de != d0) dateV["end"] = T.Iso(de);
            }
            else
            {
                dateV["end"] = Iso(de, t1 ?? t0);
            }
            var body = new JsonObject
            {
                ["parent"] = new JsonObject { ["database_id"] = Cfg.NOTION_CAL_DB },
                ["properties"] = new JsonObject
                {
                    ["Name"] = new JsonObject { ["title"] = new JsonArray(new JsonObject { ["text"] = new JsonObject { ["content"] = title } }) },
                    ["Date"] = new JsonObject { ["date"] = dateV },
                    ["유형"] = new JsonObject { ["select"] = new JsonObject { ["name"] = "일정" } },
                    ["작성자"] = new JsonObject { ["people"] = new JsonArray(new JsonObject { ["id"] = Me() }) },
                },
            };
            if (!string.IsNullOrEmpty(memo))
                body["children"] = new JsonArray(new JsonObject
                {
                    ["object"] = "block", ["type"] = "paragraph",
                    ["paragraph"] = new JsonObject { ["rich_text"] = Rich(memo) },
                });
            var res = Call("POST", "/pages", body);
            return (title, J.Str(res, "url"));
        }

        public string Archive(string pageId)
        {
            Call("PATCH", $"/pages/{pageId}", new JsonObject { ["archived"] = true });
            return pageId;
        }

        public void Disconnect()
        {
            token = new JsonObject();
            try { File.Delete(Cfg.NOTION_TOKEN); } catch (Exception) { }
        }
    }
}

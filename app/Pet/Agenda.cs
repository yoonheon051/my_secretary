// 휴일·Google 캘린더 연결·오늘 일정·내 일정 창 (Python 판 pet/agenda.py)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MySecretary
{
    public partial class Pet
    {
        HashSet<string> publicDays = new(), personalDays = new();
        Window schedWin;
        ListBox schedList;
        TextBlock schedStatus;
        List<CalEvent> schedEvents = new();

        // ---------- 휴일 ----------
        bool IsDayOff(DateTime d) => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || offDays.Contains(T.Iso(d));

        /// t0~t1 사이 시간 중 쉬는 날이 아닌 날에 속한 초
        double WorkdaySeconds(double t0, double t1)
        {
            double total = 0, t = t0;
            int guard = 0;
            while (t < t1 && guard++ < 4000)
            {
                var d = T.FromUnix(t).Date;
                double segEnd = Math.Min(t1, T.ToUnix(d.AddDays(1)));
                if (segEnd <= t) segEnd = t + 1;
                if (!IsDayOff(d)) total += segEnd - t;
                t = segEnd;
            }
            return total;
        }

        void LoadHolidayCache()
        {
            var c = J.ReadFile(Cfg.HOLIDAY_CACHE);
            publicDays = c != null ? J.Strings(J.Arr(c, "public")).ToHashSet() : new();
            personalDays = c != null ? J.Strings(J.Arr(c, "personal")).ToHashSet() : new();
            RebuildOffDays();
        }

        void RebuildOffDays() => offDays = publicDays.Union(personalDays).ToHashSet();

        readonly System.Collections.Concurrent.ConcurrentQueue<HashSet<string>> holidayQ = new();

        void UpdateHolidays(double now)
        {
            if (now - lastHolidayFetch > Cfg.HOLIDAY_REFRESH_SEC)
            {
                lastHolidayFetch = now;
                new Thread(() =>
                {
                    try { holidayQ.Enqueue(Holidays.FetchPublic()); }
                    catch (Exception) { }  // 실패하면 받아 둔 목록 그대로
                }) { IsBackground = true }.Start();
            }
            if (holidayQ.TryDequeue(out var pub))
            {
                publicDays = pub;
                RebuildOffDays();
                SaveHolidayCache();
            }
            bool off = IsDayOff(DateTime.Today);
            if (off && wasDayOff == false)
                Say("오늘은 쉬는 날!\n배고픔도 기분도 그대로 기다릴게요.", 5);
            wasDayOff = off;
        }

        // ---------- Google Calendar API ----------
        /// 캘린더 작업을 스레드에서 실행하고 결과를 gcalQ 로 (화면이 멈추지 않게)
        void GcalRun(string kind, Func<object> fn)
        {
            new Thread(() =>
            {
                try { gcalQ.Enqueue((kind, fn(), null)); }
                catch (Exception e) { gcalQ.Enqueue((kind, null, e)); }
            }) { IsBackground = true }.Start();
        }

        void GcalRun(string kind, Action fn) => GcalRun(kind, () => { fn(); return null; });

        void GcalConnect()
        {
            if (!GoogleCalendar.HasClient())
            {
                Say("client_secret.json 이 필요해요.\nGoogle Cloud Console 에서 받은 파일을\n프로그램 폴더 안 data 폴더에 넣어 주세요.", 8);
                return;
            }
            Say("브라우저에서 Google 계정으로\n'허용'을 눌러 주세요.", 8);
            GcalRun("auth", () => gcal.Authorize());
        }

        void GcalDisconnect() => GcalRun("disconnect", () => gcal.Disconnect());

        static string Err(Exception e, int n) => T.Cut(e.Message, n);

        void UpdateGcal(double now)
        {
            if (gcal.Connected && now - lastGcalSync > Cfg.GCAL_SYNC_SEC)
            {
                lastGcalSync = now;
                GcalRun("sync", () => gcal.FindDays("연차"));
            }
            if (notion.Connected && Crossed(30))
            {
                if (now - lastNotionSync > Cfg.GCAL_SYNC_SEC)  // Notion '휴가' 일정
                {
                    lastNotionSync = now;
                    GcalRun("notion_vac", () => notion.MyVacationDays());
                }
                var t = DateTime.Now;
                string today = T.Iso(t);
                if (t.Hour == Cfg.REPORT_CHECK_HOUR && reportChecked != today && !IsDayOff(t.Date))  // 평일 18시: 퇴근 전 마무리 요약
                {
                    reportChecked = today;
                    GcalRun("report", () => notion.DayWrapInfo());
                }
                if ((t.Hour, t.Minute).CompareTo(Cfg.REPORT_CLOSE_AT) >= 0 && reportClosed != today && !IsDayOff(t.Date))  // 평일 18:30: 마감 버튼을 대신 누름
                {
                    reportClosed = today;
                    var texts = ReportDirty() ? ReportParse() : null;  // 창에 쓰다 만 글이 있으면 같이 저장
                    GcalRun("report_auto", () => notion.AutoCloseReport(texts));
                }
            }
            if (!gcalQ.TryDequeue(out var item)) return;
            var (kind, result, err) = item;
            switch (kind)
            {
                case "auth":
                    if (err != null) Say($"캘린더 연결에 실패했어요.\n{Err(err, 80)}", 8);
                    else
                    {
                        Say("Google 캘린더 연결 완료!\n연차를 읽어 오고, 일정도 바로 넣을게요.", 6);
                        lastGcalSync = 0;  // 바로 연차 읽기
                        syncAnnounce = true;
                    }
                    break;
                case "sync":
                    if (err == null)
                    {
                        var days = (HashSet<string>)result;
                        ApplyVacations(days, "google");
                        if (syncAnnounce)
                            Say($"캘린더에서 연차 {days.Count(d => string.CompareOrdinal(d, T.TodayIso()) >= 0)}일을\n찾았어요. 그날은 저도 쉬어요!", 5);
                    }
                    syncAnnounce = false;
                    break;
                case "insert":
                    if (err != null) Say($"일정을 넣지 못했어요.\n{Err(err, 80)}", 8);
                    else
                    {
                        string summary = result is JsonObject jo ? J.Str(jo, "summary") ?? "" : result is ValueTuple<string, string> tp ? tp.Item1 : "";
                        Say($"캘린더에 일정을 넣었어요!\n「{T.Cut(summary, 30)}」", 5);
                        if (summary.Contains("연차")) lastGcalSync = 0;  // 연차면 바로 휴일에 반영
                    }
                    RefreshSchedule();
                    break;
                case "list":
                    if (err != null)
                    {
                        if (schedWin != null) schedStatus.Text = $"불러오지 못했어요: {Err(err, 60)}";
                    }
                    else ShowSchedule((List<CalEvent>)result);
                    break;
                case "delete":
                    if (err != null) Say($"일정을 지우지 못했어요.\n{Err(err, 80)}", 8);
                    else
                    {
                        Say("일정을 지웠어요.", 3);
                        lastGcalSync = 0;  // 지운 게 연차였을 수도 있으니 다시 읽기
                    }
                    RefreshSchedule();
                    break;
                case "agenda":
                    if (err != null) Say($"오늘 일정을 불러오지 못했어요.\n{Err(err, 80)}", 6);
                    else
                    {
                        todayData = ((List<CalEvent>, List<Todo>))result;
                        todayAt = T.Now();
                        Say(AgendaText(todayData.Value.events, todayData.Value.todos), 14);
                    }
                    break;
                case "status_today":
                    if (err == null)
                    {
                        todayData = ((List<CalEvent>, List<Todo>))result;
                        todayAt = T.Now();
                        RefreshStatus();
                    }
                    break;
                case "notion_vac":
                    if (err == null) ApplyVacations((HashSet<string>)result, "notion");
                    break;
                case "report":  // 퇴근 전 마무리 요약
                    if (err == null)
                    {
                        Say(WrapText((DayWrap)result), 20);
                        if (state is "idle" or "walk" or "sleep" or "home") SetState("happy", 1.0);
                    }
                    break;
                case "morning":  // 출근 인사 + 오늘 할 일
                    if (err == null)
                    {
                        var (ev, td) = ((List<CalEvent>, List<Todo>))result;
                        Say(MorningText(ev, td), 15);
                        if (state is "idle" or "walk" or "sleep" or "home") SetState("happy", 1.2);
                    }
                    break;
                case "todos":
                    ShowTodos((List<Todo>)result, err);
                    break;
                case "todo_done":
                case "todo_add":
                    if (err != null) Say($"Notion 에 반영하지 못했어요.\n{Err(err, 80)}", 8);
                    else
                    {
                        Say(kind == "todo_done" ? "할 일을 완료했어요! 수고했어요." : "할 일을 Notion 에 넣었어요!", 4);
                        if (kind == "todo_done") Gain(0, 3);
                        todayAt = 0;  // 상태 카드를 다음에 열 때 할 일 수를 다시 읽게
                    }
                    RefreshTodos();
                    break;
                case "todo_save":  // 할 일 창에서 저장
                    if (err != null)
                    {
                        Say($"Notion 에 반영하지 못했어요.\n{Err(err, 80)}", 8);
                        if (TodoAlive())
                        {
                            todoStatus.Text = "실패했어요 (쓴 내용은 그대로예요)";
                            TodoLock(false);
                        }
                        return;  // 실패하면 다시 불러오지 않고 쓰던 내용을 남김
                    }
                    {
                        var (summary, done) = ((string, int))result;
                        todayAt = 0;
                        if (done > 0) Gain(0, 3);
                        if (TodoAlive()) todoStatus.Text = $"저장했어요 ({summary})";
                        else Say($"할 일을 저장했어요! ({summary})", 3);
                        RefreshTodos();
                    }
                    break;
                case "report_auto":  // 18:30 자동 마감
                    if (err != null) Say($"18:30 자동 마감에 실패했어요.\n{Err(err, 80)}", 8);
                    else if ((string)result == "closed") Say("18:30이라 일일 업무를 마감했어요!", 5);
                    if (ReportAlive()) RefreshReport();
                    break;
                case "report_view":
                    ShowReport((ReportData)result, err);
                    break;
                case "report_edit":  // 일일 업무 창에서 쓰기·수정·삭제·마감
                    if (err != null)
                    {
                        Say($"일일 업무에 반영하지 못했어요.\n{Err(err, 80)}", 8);
                        if (ReportAlive())
                        {
                            repStatus.Text = "실패했어요 (쓴 내용은 그대로예요)";
                            if (repData != null && repData.Exists)
                            {
                                repText.IsReadOnly = false;
                                repSaveBtn.IsEnabled = true;
                            }
                        }
                        return;  // 실패하면 다시 불러오지 않고 쓰던 글을 남김
                    }
                    if (ReportAlive()) repStatus.Text = "반영했어요";
                    else Say("일일 업무를 반영했어요!", 3);
                    RefreshReport();
                    break;
                case "disconnect":
                    Say("Google 캘린더 연결을 끊었어요.", 3);
                    break;
                case "notion_auth":
                    if (err != null) Say($"Notion 연결에 실패했어요.\n{Err(err, 90)}", 10);
                    else GcalRun("notion_check", () => notion.Check());
                    break;
                case "notion_check":
                    if (err != null) Say($"Notion 에 연결은 됐는데 읽지 못했어요.\n{Err(err, 90)}", 10);
                    else
                    {
                        var (ws, dbs) = ((string, List<string>))result;
                        string shown = string.Join(", ", dbs.Take(4)) + (dbs.Count > 4 ? $" 외 {dbs.Count - 4}개" : "");
                        Say($"Notion 연결 완료! ({ws})\n볼 수 있는 데이터베이스 {dbs.Count}개\n{shown}", 10);
                    }
                    break;
            }
        }

        // ---------- 오늘 일정 한눈에 ----------
        const int AGENDA_MAX = 6;  // 말풍선에 보여 줄 최대 일정 수

        bool HasScheduleSource => gcal.Connected || notion.Connected;

        /// Google 캘린더 일정 + Notion 팀 일정을 한 목록으로 (시간 순). 스레드에서 부름
        List<CalEvent> GatherEvents(int days)
        {
            var events = new List<CalEvent>();
            if (gcal.Connected) events.AddRange(gcal.ListEvents(days));
            if (notion.Connected)
            {
                var today = DateTime.Today;
                events.AddRange(notion.TeamEvents(today, today.AddDays(days)));
            }
            return events.OrderBy(ev => T.Cut(ev.Start, 10), StringComparer.Ordinal).ThenBy(ev => ev.AllDay ? 0 : 1)
                .ThenBy(ev => ev.Start, StringComparer.Ordinal).ToList();
        }

        /// 오늘 일정(Google + Notion 팀 일정)과 내 Notion 할 일
        (List<CalEvent>, List<Todo>) GatherToday()
        {
            var todos = notion.Connected ? notion.MyTodos() : null;
            return (GatherEvents(1), todos);
        }

        void ShowAgenda()
        {
            agendaDate = T.TodayIso();
            Say("오늘 일정을 확인해 볼게요...", 3);
            GcalRun("agenda", () => GatherToday());
        }

        /// '오늘 일정 3개예요\n· 10:00~11:00 주간 회의 (끝남)\n· [팀] 하루 종일 장비 점검' + 오늘 할 일 말풍선 내용
        string AgendaText(List<CalEvent> events, List<Todo> todos = null)
        {
            var lines = events.Count > 0 ? AgendaEventLines(events) : new List<string> { "오늘은 일정이 없어요." };
            string today = T.TodayIso();
            if (todos != null)
            {
                var due = todos.Where(t => t.Due != null && string.CompareOrdinal(t.Due, today) <= 0).ToList();
                var late = due.Where(t => string.CompareOrdinal(t.Due, today) < 0).ToList();
                if (due.Count > 0)
                {
                    lines.Add($"할 일: 오늘 마감 {due.Count - late.Count}개 · 기한 지남 {late.Count}개");
                    foreach (var t in due.Take(4))
                        lines.Add($"· {T.Cut(t.Title, 22)}" + (string.CompareOrdinal(t.Due, today) < 0 ? " (기한 지남)" : " (오늘)"));
                }
                else if (todos.Count > 0)
                    lines.Add($"할 일: 오늘 마감은 없어요 (남은 할 일 {todos.Count}개)");
            }
            if (events.Count == 0 && !(todos != null && todos.Any(t => t.Due != null && string.CompareOrdinal(t.Due, today) <= 0)))
                lines.Add("여유로운 하루 보내요!");
            return string.Join("\n", lines);
        }

        /// '오늘도 수고했어요! / 끝낸 할 일 2개: ... / 남은 할 일 3개 (기한 지남 1) / 일일 업무 ...'
        string WrapText(DayWrap w)
        {
            string today = T.TodayIso();
            var lines = new List<string> { "오늘도 수고했어요! 마무리 요약이에요." };
            var done = w.Done;
            if (done.Count > 0)
            {
                string names = string.Join(", ", done.Take(3).Select(t => T.Cut(t, 14))) + (done.Count > 3 ? $" 외 {done.Count - 3}개" : "");
                lines.Add($"· 끝낸 할 일 {done.Count}개: {names}");
            }
            else
                lines.Add("· 오늘 완료로 바꾼 할 일은 없어요");
            var todos = w.Todos;
            int late = todos.Count(t => t.Due != null && string.CompareOrdinal(t.Due, today) < 0);
            int dueN = todos.Count(t => t.Due == today);
            string extra = string.Join(", ", new[] { dueN > 0 ? $"오늘 마감 {dueN}" : "", late > 0 ? $"기한 지남 {late}" : "" }.Where(s => s.Length > 0));
            lines.Add($"· 남은 할 일 {todos.Count}개" + (extra.Length > 0 ? $" ({extra})" : ""));
            var r = w.Report;
            if (r.Done)
                lines.Add("· 일일 업무 Done 완료!");
            else
            {
                reportUrl = r.Url ?? $"https://www.notion.so/{Cfg.NOTION_CAL_DB.Replace("-", "")}";
                lines.Add("· 일일 업무 " + (r.Exists ? "아직 Done 이 아니에요" : "아직 안 썼어요") + " (18:30 마감)\n  저를 클릭하면 열어 드릴게요");
            }
            return string.Join("\n", lines);
        }

        /// '좋은 아침이에요! / 오늘 일정 2개 · 첫 일정 10:00 ... / 할 일: 오늘 마감 1개, 기한 지남 1개'
        string MorningText(List<CalEvent> events, List<Todo> todos)
        {
            string today = T.TodayIso();
            var lines = new List<string> { "좋은 아침이에요!" };
            lines.Add(events.Count > 0 ? $"· 오늘 일정 {events.Count}개 · {NextEventText(events)}" : "· 오늘은 일정이 없어요");
            if (todos != null)
            {
                var due = todos.Where(t => t.Due == today).ToList();
                var late = todos.Where(t => t.Due != null && string.CompareOrdinal(t.Due, today) < 0).ToList();
                if (due.Count > 0 || late.Count > 0)
                {
                    var parts = new[] { due.Count > 0 ? $"오늘 마감 {due.Count}개" : "", late.Count > 0 ? $"기한 지남 {late.Count}개" : "" }.Where(s => s.Length > 0);
                    lines.Add("· 할 일: " + string.Join(", ", parts));
                    foreach (var t in late.Concat(due).Take(3))
                        lines.Add($"   - {T.Cut(t.Title, 22)}");
                }
                else
                    lines.Add($"· 오늘 마감인 할 일은 없어요 (남은 할 일 {todos.Count}개)");
            }
            return string.Join("\n", lines);
        }

        List<string> AgendaEventLines(List<CalEvent> events)
        {
            var now = DateTime.Now;
            var today = now.Date;
            var lines = new List<string> { $"오늘 일정 {events.Count}개예요" };
            foreach (var ev in events.Take(AGENDA_MAX))
            {
                string when, st;
                if (ev.AllDay)
                {
                    when = "하루 종일 ";
                    st = "";
                }
                else
                {
                    var s = T.LocalTime(ev.Start);
                    var e = !string.IsNullOrEmpty(ev.End) ? T.LocalTime(ev.End) : s;
                    string sTxt = s.Date == today ? T.Hm(s) : "어제부터";
                    string eTxt = e.Date == today ? T.Hm(e) : $"{e.Month}/{e.Day} {T.Hm(e)}";
                    when = $"{sTxt}~{eTxt}";
                    st = e <= now ? " (끝남)" : s <= now ? " (진행 중)" : "";
                }
                string tag = ev.Source == "notion" ? "[팀] " : "";
                lines.Add($"· {when} {tag}{T.Cut(ev.Summary, 20)}{st}");
            }
            if (events.Count > AGENDA_MAX) lines.Add($"  외 {events.Count - AGENDA_MAX}개");
            return lines;
        }

        /// 내 휴가 날짜를 휴일에 반영. 출처별(google 연차 / notion 휴가 / mail)로 받아서 합침.
        /// 지난 휴가는 꺼 둔 동안의 계산에 필요해서 120일까지 남겨 둠
        void ApplyVacations(HashSet<string> days, string source = "google")
        {
            vacSources[source] = new HashSet<string>(days);
            string today = T.TodayIso(), keepFrom = T.Iso(DateTime.Today.AddDays(-120));
            var past = personalDays.Where(d => string.CompareOrdinal(keepFrom, d) <= 0 && string.CompareOrdinal(d, today) < 0);
            var nw = past.Union(vacSources.Values.SelectMany(v => v)).ToHashSet();
            if (!nw.SetEquals(personalDays))
            {
                personalDays = nw;
                RebuildOffDays();
                SaveHolidayCache();
            }
        }

        void SaveHolidayCache()
        {
            try
            {
                var d = new JsonObject
                {
                    ["public"] = J.List(publicDays.OrderBy(x => x, StringComparer.Ordinal)),
                    ["personal"] = J.List(personalDays.OrderBy(x => x, StringComparer.Ordinal)),
                    ["t"] = T.Now(),
                };
                File.WriteAllText(Cfg.HOLIDAY_CACHE, d.ToJsonString(), new UTF8Encoding(false));
            }
            catch (Exception) { }
        }

        // ---------- 내 일정 창 ----------
        const string WEEKDAYS_KO = "월화수목금토일";

        static string Weekday(DateTime d) => WEEKDAYS_KO[((int)d.DayOfWeek + 6) % 7].ToString();

        /// 목록에 보일 한 줄: '10/22(수) 14:00~15:00  팀 회의' / '10/23(목) 하루 종일  연차'
        static string EventLabel(CalEvent ev)
        {
            var d = T.ParseDate(ev.Start);
            string headS = $"{d.Month}/{d.Day}({Weekday(d)})";
            string when;
            if (ev.AllDay)
            {
                var last = !string.IsNullOrEmpty(ev.End) ? T.ParseDate(ev.End).AddDays(-1) : d;
                when = last <= d ? "하루 종일" : $"~{last.Month}/{last.Day} 종일";
            }
            else
            {
                var e = !string.IsNullOrEmpty(ev.End) ? T.ParseDate(ev.End) : d;
                string endHm = ev.End != null && ev.End.Length >= 16 ? ev.End.Substring(11, 5) : "";
                string tail = e == d ? endHm : $"{e.Month}/{e.Day} {endHm}";
                when = $"{(ev.Start.Length >= 16 ? ev.Start.Substring(11, 5) : "")}~{tail}";
            }
            string tag = ev.Source == "notion" ? "[팀] " : "";
            return $"{headS} {when,-11} {tag}{ev.Summary}";
        }

        /// 오늘부터 2주 일정 목록 + 일정 추가 칸. 목록은 캘린더에서 읽어 오고, 추가·삭제는 캘린더에 바로 반영
        void ScheduleWindow()
        {
            if (schedWin != null)
            {
                schedWin.Activate();
                return;
            }
            var d = new DialogWindow("내 일정 - Google 캘린더 · Notion 팀 일정", 14, 12);
            dialog = schedWin = d;
            d.Closed += (s, e) =>
            {
                schedWin = null;
                if (dialog == d) dialog = null;
            };
            var f = d.Body;
            f.Children.Add(Ui.Lbl("앞으로 2주 일정", 10, true));
            schedList = new ListBox
            {
                Width = 470, Height = 210, FontFamily = Theme.Font, FontSize = Theme.Pt(10), Margin = new Thickness(0, 4, 0, 4),
                Background = Theme.B(Theme.UI_FIELD), BorderBrush = Theme.B(Theme.UI_LINE),
            };
            f.Children.Add(schedList);
            var bar = new DockPanel();
            schedStatus = Ui.Note("");
            var btns = Ui.Row(Ui.M(Ui.Btn("새로고침", RefreshSchedule), 2, 0, 2, 0), Ui.M(Ui.Btn("선택한 일정 삭제", DeleteSelectedEvent), 2, 0, 0, 0));
            DockPanel.SetDock(btns, Dock.Right);
            bar.Children.Add(btns);
            bar.Children.Add(schedStatus);
            f.Children.Add(bar);

            f.Children.Add(Ui.Sep());
            f.Children.Add(Ui.Lbl("일정 추가", 10, true));
            var form = new Ui.Form();
            form.G.Margin = new Thickness(0, 4, 0, 0);
            f.Children.Add(form.G);
            var now = DateTime.Now;
            var start0 = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0).AddHours(1);
            var title = form.Add("제목", Ui.Box(36));
            var day = Ui.Box(11, T.Iso(now));
            var endDay = Ui.Box(11, T.Iso(now));
            form.Add("날짜", Ui.Row(day, Ui.M(Ui.Lbl("~"), 4, 0, 4, 0), endDay));
            DatePick.Attach(day, picked =>
            {
                // 시작일이 종료일보다 늦으면 종료일도 같은 날로
                if (!DateTime.TryParseExact(endDay.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var ed) || ed < picked)
                    endDay.Text = T.Iso(picked);
            });
            DatePick.Attach(endDay);
            var start = Ui.Box(6, T.Hm(start0));
            var end = Ui.Box(6, T.Hm(start0.AddHours(1)));
            var allday = Ui.Check("하루 종일", false);
            form.Add("시간", Ui.Row(start, Ui.M(Ui.Lbl("~"), 4, 0, 4, 0), end, Ui.M(allday, 10, 0, 0, 0)));
            var memo = form.Add("메모", Ui.Box(36));
            // 저장 위치: Notion 팀 일정(기본) / Google 캘린더
            var toNotion = new RadioButton { Content = "Notion 팀 일정", FontFamily = Theme.Font, IsChecked = notion.Connected, GroupName = "dest" };
            var toGoogle = new RadioButton { Content = "Google 캘린더", FontFamily = Theme.Font, IsChecked = !notion.Connected, GroupName = "dest", Margin = new Thickness(8, 0, 0, 0) };
            var destRow = Ui.Row();
            if (notion.Connected) destRow.Children.Add(toNotion);
            if (gcal.Connected) destRow.Children.Add(toGoogle);
            form.Add("저장 위치", destRow);
            var warn = Ui.Warn();
            var addBtn = Ui.Btn("추가", null, 8);
            var bottom = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(addBtn, Dock.Right);
            bottom.Children.Add(addBtn);
            bottom.Children.Add(warn);
            f.Children.Add(bottom);
            f.Children.Add(Ui.M(Ui.Note("제목에 '연차'를 넣으면 그날은 쉬어요."), 0, 6, 0, 0));

            void Submit()
            {
                string t = title.Text.Trim();
                if (t.Length == 0)
                {
                    warn.Text = "제목을 입력해 주세요.";
                    return;
                }
                if (!DateTime.TryParseExact(day.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dd)
                    || !DateTime.TryParseExact(endDay.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var de))
                {
                    warn.Text = "날짜는 2026-10-21, 시간은 14:00 처럼 적어 주세요.";
                    return;
                }
                TimeSpan? st = null, en = null;
                if (allday.IsChecked != true)
                {
                    if (!TimeSpan.TryParseExact(start.Text.Trim(), @"h\:mm", CultureInfo.InvariantCulture, out var a)
                        || !TimeSpan.TryParseExact(end.Text.Trim(), @"h\:mm", CultureInfo.InvariantCulture, out var b)
                        || a.TotalHours >= 24 || b.TotalHours >= 24)
                    {
                        warn.Text = "날짜는 2026-10-21, 시간은 14:00 처럼 적어 주세요.";
                        return;
                    }
                    st = a;
                    en = b;
                }
                if (de < dd)
                {
                    warn.Text = "종료일이 시작일보다 빨라요.";
                    return;
                }
                if (st != null && de > dd && de + en.Value <= dd + st.Value)
                {
                    warn.Text = "끝나는 시간이 시작 시간보다 빨라요.";
                    return;
                }
                string note = memo.Text.Trim();
                warn.Text = "";
                title.Text = "";
                memo.Text = "";
                if (notion.Connected && toNotion.IsChecked == true)
                {
                    schedStatus.Text = "Notion 팀 일정에 넣는 중...";
                    GcalRun("insert", () => notion.AddTeamEvent(t, dd, de, st, en, note));
                }
                else
                {
                    schedStatus.Text = "Google 캘린더에 넣는 중...";
                    GcalRun("insert", () => gcal.InsertEvent(t, dd, de, st, en, note));
                }
            }

            addBtn.Click += (s, e) => Submit();
            title.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) Submit();
            };
            d.Show();
            title.Focus();
            RefreshSchedule();
        }

        void RefreshSchedule()
        {
            if (schedWin != null)
            {
                schedStatus.Text = "불러오는 중...";
                GcalRun("list", () => GatherEvents(14));
            }
        }

        void DeleteSelectedEvent()
        {
            int sel = schedList.SelectedIndex;
            if (sel < 0 || sel >= schedEvents.Count)
            {
                schedStatus.Text = "지울 일정을 목록에서 골라 주세요.";
                return;
            }
            var ev = schedEvents[sel];
            bool isNotion = ev.Source == "notion";
            if (isNotion && !ev.Mine)
            {
                schedStatus.Text = "팀 일정은 내가 쓴 것만 지울 수 있어요.";
                return;
            }
            string where = isNotion ? "Notion 팀 일정" : "Google 캘린더";
            if (Ui.AskYesNo(schedWin, "일정 삭제", $"이 일정을 {where}에서 삭제할까요?\n\n{EventLabel(ev)}"))
            {
                schedStatus.Text = "삭제하는 중...";
                if (isNotion) GcalRun("delete", () => notion.Archive(ev.Id));  // Notion 은 휴지통으로 (30일 안에 되살릴 수 있음)
                else GcalRun("delete", () => gcal.DeleteEvent(ev.Id));
            }
        }

        void ShowSchedule(List<CalEvent> events)
        {
            if (schedWin == null) return;
            schedEvents = events;
            schedList.Items.Clear();
            foreach (var ev in events) schedList.Items.Add(EventLabel(ev));
            if (events.Count == 0) schedList.Items.Add("  앞으로 2주 동안 일정이 없어요.");
            schedStatus.Text = $"{events.Count}개 · {DateTime.Now:HH:mm} 기준";
        }
    }
}

// Notion 연결과 내 할 일 창, 수치 줄이기 (Python 판 pet/notion_ui.py)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MySecretary
{
    public partial class Pet
    {
        // ---------- Notion ----------
        /// Notion 연결 창: OAuth 클라이언트 ID·시크릿을 넣고 '연결' → 브라우저에서 허용
        void NotionSetup()
        {
            var d = new DialogWindow("Notion 연결");
            dialog = d;
            var f = d.Body;
            f.Children.Add(Ui.M(Ui.Lbl("Notion 통합(OAuth) 설정 화면에서 아래 두 값을 복사해 붙여넣으세요.\n"
                                     + "통합의 '리디렉션 URI'에는 아래 주소가 그대로 들어가 있어야 해요."), 0, 0, 0, 8));
            var form = new Ui.Form();
            f.Children.Add(form.G);
            var uri = form.Add("리디렉션 URI", Ui.Box(42, Cfg.NOTION_REDIRECT));
            uri.IsReadOnly = true;
            var cid = form.Add("클라이언트 ID", Ui.Box(42));
            var csec = form.Add("클라이언트 시크릿", Ui.Pw(42));
            var cur = NotionClient.ClientInfo();
            if (!string.IsNullOrEmpty(J.Str(cur, "client_id"))) cid.Text = J.Str(cur, "client_id");
            f.Children.Add(Ui.M(Ui.Note("'연결'을 누르면 브라우저에 Notion 허용 화면이 떠요. 페이지 선택에서\n"
                                      + $"'{Cfg.NOTION_PAGE_NAME}'을 체크하고 허용을 눌러 주세요.\n"
                                      + "입력한 값과 받은 열쇠는 이 PC의 내 Windows 계정에서만 풀 수 있게 암호화해서 저장해요."), 0, 8, 0, 8));
            var warn = Ui.Warn();

            void Go()
            {
                string a = cid.Text.Trim(), b = csec.Password.Trim();
                if (a.Length == 0 || b.Length == 0)
                {
                    warn.Text = "클라이언트 ID와 시크릿을 둘 다 넣어 주세요.";
                    return;
                }
                NotionClient.SaveClient(a, b);
                d.Close();
                Say($"브라우저에서 Notion '허용'을 눌러 주세요.\n(페이지 선택: {Cfg.NOTION_PAGE_NAME})", 10);
                GcalRun("notion_auth", () => notion.Authorize());
            }

            var btns = Ui.Row(Ui.M(Ui.Btn("연결", Go, 8), 4, 0, 4, 0), Ui.Btn("취소", d.Close, 8));
            btns.HorizontalAlignment = HorizontalAlignment.Right;
            f.Children.Add(btns);
            f.Children.Add(warn);
            d.Show();
            if (cid.Text.Length > 0) csec.Focus();
            else cid.Focus();
        }

        void NotionDisconnect()
        {
            notion.Disconnect();
            Say("Notion 연결을 끊었어요.", 3);
        }

        // ---------- 내 할 일 창 (Notion TODO, 표처럼 칸마다 바로 고침) ----------
        class TodoRow
        {
            public Todo Item;
            public TextBox Title, Due;
            public ComboBox Cat;
            public CheckBox Done;
            public bool Del;
            public List<Control> Inputs = new();
        }

        Window todoWin;
        StackPanel todoGrid;
        ScrollViewer todoScroll;
        TextBlock todoStatus, todoWarn;
        Button todoSaveBtn;
        List<Todo> todoItems = new();
        readonly List<TodoRow> todoRows = new();
        bool todoLoaded, todoBusy;
        static readonly (string name, double width)[] TODO_COLS = { ("", 30), ("할 일", 300), ("기한", 120), ("분류", 110), ("", 60) };

        /// '10/30' 처럼 연도 없이 쓴 날짜: 올해로, 두 달 넘게 지난 날짜면 내년으로 (없는 날짜면 예외)
        static DateTime TodoMd(int m, int d)
        {
            var today = DateTime.Today;
            var xd = new DateTime(today.Year, m, d);
            return xd >= today.AddDays(-60) ? xd : new DateTime(today.Year + 1, m, d);
        }

        /// 기한 칸에 보이는 글: 짧게 써도 같은 날이면 '10/30', 아니면 '2027-01-05'
        static string TodoDueText(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return "";
            var d = T.ParseDate(iso);
            bool shortOk;
            try { shortOk = TodoMd(d.Month, d.Day) == d; }
            catch (Exception) { shortOk = false; }
            return shortOk ? $"{d.Month}/{d.Day}" : T.Iso(d);
        }

        /// 기한 칸 글 → (날짜 또는 null, 오류). '10/30'·'2026-10-30' 모두 가능
        static (DateTime? due, string err) TodoParseDue(string s)
        {
            s = s.Trim();
            if (s.Length == 0) return (null, null);
            if (!Regex.IsMatch(s, @"^\d{1,4}[-/.]\d{1,2}([-/.]\d{1,2})?$"))
                return (null, $"기한 '{s}' 은 10/30 이나 2026-10-30 처럼 적어 주세요.");
            var parts = Regex.Split(s, @"[-/.]").Select(int.Parse).ToArray();
            try
            {
                if (parts.Length == 3)
                    return (new DateTime(parts[0] + (parts[0] < 100 ? 2000 : 0), parts[1], parts[2]), null);
                return (TodoMd(parts[0], parts[1]), null);
            }
            catch (Exception)
            {
                return (null, $"기한 '{s}' 는 없는 날짜예요.");
            }
        }

        Grid TodoRowGrid()
        {
            var g = new Grid { Background = Theme.B(Theme.UI_LINE) };
            foreach (var (_, w) in TODO_COLS)
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
            return g;
        }

        void TodoWindow()
        {
            if (TodoAlive())
            {
                todoWin.Activate();
                return;
            }
            var d = new DialogWindow("내 할 일 - Notion TODO", 14, 12);
            dialog = todoWin = d;
            d.Closed += (s, e) =>
            {
                todoWin = null;
                if (dialog == d) dialog = null;
            };
            var f = d.Body;
            f.Children.Add(Ui.Lbl("내 할 일 (담당자가 나, 완료 아님)", 10, true));
            var outer = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
            // 1행(머리글)은 스크롤 밖에 고정, 2행부터 아래 칸에서 스크롤
            var headG = TodoRowGrid();
            for (int c = 0; c < TODO_COLS.Length; c++)
            {
                var lab = Ui.Lbl(TODO_COLS[c].name, 9, true, Theme.UI_SUB);
                lab.Background = Theme.B(Theme.UI_TRACK);
                lab.Padding = new Thickness(4, 3, 4, 3);
                lab.Margin = new Thickness(0, 0, 1, 1);
                Grid.SetColumn(lab, c);
                headG.Children.Add(lab);
            }
            outer.Children.Add(new DockPanel { Children = { headG } });
            todoGrid = new StackPanel { Background = Theme.B(Theme.UI_LINE) };  // 칸 사이 1px 틈에 이 배경이 비쳐 표의 선이 됨
            todoScroll = new ScrollViewer { Height = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Visible, Content = todoGrid, Background = Theme.B(Theme.UI_FIELD) };
            outer.Children.Add(todoScroll);
            f.Children.Add(outer);
            d.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    TodoSave();
                    e.Handled = true;
                }
            };
            var bar = new DockPanel();
            todoStatus = Ui.Note("");
            todoSaveBtn = Ui.Btn("저장 (Ctrl+S)", TodoSave, 12);
            var btns = Ui.Row(Ui.M(todoSaveBtn, 2, 0, 2, 0), Ui.Btn("새로고침", TodoReload));
            DockPanel.SetDock(btns, Dock.Right);
            bar.Children.Add(btns);
            bar.Children.Add(todoStatus);
            f.Children.Add(bar);
            todoWarn = Ui.Warn();
            f.Children.Add(todoWarn);
            f.Children.Add(Ui.M(Ui.Note("칸을 눌러 바로 고쳐요 · 맨 아래 빈 줄에 쓰면 새 할 일 · ☐ 는 완료 · ✕ 는 삭제(휴지통) · 저장해야 반영돼요"), 0, 2, 0, 0));
            todoItems = new();
            todoRows.Clear();
            todoLoaded = todoBusy = false;
            d.Show();
            RefreshTodos();
        }

        bool TodoAlive() => todoWin != null;

        bool TodoDirty()
        {
            if (!TodoAlive() || !todoLoaded) return false;
            var (plan, err) = TodoPlanNow();
            return err != null || plan.Count > 0;
        }

        void RefreshTodos()
        {
            if (TodoAlive())
            {
                todoStatus.Text = "불러오는 중...";
                GcalRun("todos", () => notion.MyTodos());
            }
        }

        void TodoReload()
        {
            if (TodoDirty() && !Ui.AskYesNo(todoWin, "새로고침", "저장하지 않은 내용이 사라져요. 그래도 새로 불러올까요?"))
                return;
            RefreshTodos();
        }

        void ShowTodos(List<Todo> todos, Exception err = null)
        {
            if (!TodoAlive()) return;
            if (err != null)
            {
                todoStatus.Text = $"불러오지 못했어요: {Err(err, 60)}";
                return;
            }
            todoItems = todos;
            todoLoaded = true;
            todoRows.Clear();
            todoGrid.Children.Clear();
            foreach (var t in todos) TodoAddRow(t);
            TodoAddRow(null);
            TodoLock(false);
            todoScroll.ScrollToTop();
            todoWarn.Text = "";
            TodoChanged();
            todoStatus.Text = $"{todos.Count}개 · {DateTime.Now:HH:mm} 기준";
        }

        static Border Cell(UIElement child) => new() { Background = Theme.B(Theme.UI_FIELD), Margin = new Thickness(0, 0, 1, 1), Child = child };

        /// 표에 한 줄 추가 (item 이 null 이면 새 할 일을 쓰는 빈 줄)
        void TodoAddRow(Todo item)
        {
            var rec = new TodoRow { Item = item };
            todoRows.Add(rec);
            bool late = item?.Due != null && string.CompareOrdinal(item.Due, T.TodayIso()) < 0;
            var cats = new[] { "(없음)" }.Concat(Cfg.NOTION_TODO_CATEGORIES)
                .Concat(todoItems.Where(t => !string.IsNullOrEmpty(t.Category)).Select(t => t.Category)).Distinct().ToArray();
            var g = TodoRowGrid();

            var chk = new CheckBox { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (item != null)
            {
                rec.Done = chk;
                chk.Click += (s, e) => TodoStyleRow(rec);
                rec.Inputs.Add(chk);
            }
            else chk.Visibility = Visibility.Hidden;
            var c0 = Cell(chk);
            g.Children.Add(c0);

            var title = new TextBox
            {
                Text = item?.Title ?? "", FontFamily = Theme.Font, FontSize = Theme.Pt(10), BorderThickness = new Thickness(0),
                Background = Theme.B(Theme.UI_FIELD), Foreground = Theme.B(Theme.UI_TEXT), Padding = new Thickness(2, 3, 2, 3),
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            title.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) TodoNextRow(rec);
            };
            rec.Title = title;
            rec.Inputs.Add(title);
            var c1 = Cell(title);
            Grid.SetColumn(c1, 1);
            g.Children.Add(c1);

            var due = new TextBox
            {
                Text = item != null ? TodoDueText(item.Due) : "", Width = 90, FontFamily = Theme.Font, FontSize = Theme.Pt(10),
                BorderThickness = new Thickness(0), Background = Theme.B(Theme.UI_FIELD),
                Foreground = Theme.B(late ? Theme.WARN : Theme.UI_TEXT), Padding = new Thickness(2, 3, 2, 3),
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            DatePick.Attach(due);
            var clear = new Button
            {
                Content = "×", BorderThickness = new Thickness(0), Background = Theme.B(Theme.UI_FIELD),
                Foreground = Theme.B(Theme.UI_SUB), Cursor = Cursors.Hand, Padding = new Thickness(4, 0, 4, 0),
            };
            clear.Click += (s, e) => due.Text = "";
            rec.Due = due;
            rec.Inputs.Add(due);
            rec.Inputs.Add(clear);
            var c2 = Cell(Ui.Row(due, clear));
            Grid.SetColumn(c2, 2);
            g.Children.Add(c2);

            var cat = Ui.Combo(cats, item != null && !string.IsNullOrEmpty(item.Category) ? item.Category : "(없음)");
            cat.BorderThickness = new Thickness(0);
            rec.Cat = cat;
            rec.Inputs.Add(cat);
            var c3 = Cell(cat);
            Grid.SetColumn(c3, 3);
            g.Children.Add(c3);

            var acts = Ui.Row();
            if (item != null)
            {
                var o = new Button { Content = "↗", BorderThickness = new Thickness(0), Background = Theme.B(Theme.UI_FIELD), Foreground = Theme.B(Theme.UI_SKY), Cursor = Cursors.Hand, Margin = new Thickness(4, 0, 0, 0) };
                o.Click += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(item.Url)) Win32.OpenUrl(item.Url);
                };
                var xb = new Button { Content = "✕", BorderThickness = new Thickness(0), Background = Theme.B(Theme.UI_FIELD), Foreground = Theme.B(Theme.WARN), Cursor = Cursors.Hand, Margin = new Thickness(6, 0, 0, 0) };
                xb.Click += (s, e) =>
                {
                    rec.Del = !rec.Del;
                    TodoStyleRow(rec);
                };
                acts.Children.Add(o);
                acts.Children.Add(xb);
                rec.Inputs.Add(o);
                rec.Inputs.Add(xb);
            }
            var c4 = Cell(acts);
            Grid.SetColumn(c4, 4);
            g.Children.Add(c4);
            todoGrid.Children.Add(g);

            title.TextChanged += (s, e) => TodoOnEdit(rec);
            due.TextChanged += (s, e) => TodoOnEdit(rec);
            cat.SelectionChanged += (s, e) => TodoOnEdit(rec);
        }

        void TodoOnEdit(TodoRow rec)
        {
            // 맨 아래 빈 줄에 쓰기 시작하면 다음 빈 줄을 하나 더 만들어 줌
            if (rec == todoRows[^1] && rec.Item == null && rec.Title.Text.Trim().Length > 0)
                TodoAddRow(null);
            TodoChanged();
        }

        void TodoNextRow(TodoRow rec)
        {
            int i = todoRows.IndexOf(rec);
            if (i + 1 < todoRows.Count) todoRows[i + 1].Title.Focus();
        }

        /// 완료·삭제로 표시한 줄은 취소선 + 흐리게
        void TodoStyleRow(TodoRow rec)
        {
            bool off = rec.Done?.IsChecked == true || rec.Del;
            rec.Title.TextDecorations = off ? TextDecorations.Strikethrough : null;
            rec.Title.Foreground = Theme.B(off ? Theme.UI_SUB : Theme.UI_TEXT);
            TodoChanged();
        }

        void TodoLock(bool flag)
        {
            todoBusy = flag;
            foreach (var rec in todoRows)
                foreach (var w in rec.Inputs)
                    w.IsEnabled = !flag;
            todoSaveBtn.IsEnabled = !flag;
        }

        void TodoChanged()
        {
            if (!TodoAlive() || !todoLoaded || todoBusy) return;
            var (plan, err) = TodoPlanNow();
            int n = plan?.Count ?? 0;
            if (err != null) todoStatus.Text = "고치는 중...";
            else if (n > 0) todoStatus.Text = $"저장하지 않은 변경 {n}개";
            else todoStatus.Text = $"{todoItems.Count}개 · {DateTime.Now:HH:mm} 기준";
        }

        static string Squash(string s) => string.Join(" ", (s ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries));

        /// 표 내용 → 바뀐 것 계획. 오류가 있으면 (null, 메시지)
        (TodoPlan plan, string err) TodoPlanNow()
        {
            var plan = new TodoPlan();
            foreach (var rec in todoRows)
            {
                var it = rec.Item;
                string title = Squash(rec.Title.Text);
                var (due, err) = TodoParseDue(rec.Due.Text);
                string cat = rec.Cat.SelectedItem as string;
                if (cat == "(없음)") cat = null;
                if (it == null)
                {
                    if (title.Length == 0)
                    {
                        if (rec.Due.Text.Trim().Length > 0 || cat != null)
                            return (null, "새 줄에 기한·분류만 있고 할 일 제목이 없어요.");
                        continue;
                    }
                    if (err != null) return (null, $"'{title}': {err}");
                    plan.Add.Add((title, due, cat));
                    continue;
                }
                if (rec.Del)
                {
                    plan.Delete.Add(it.Id);
                    continue;
                }
                if (rec.Done?.IsChecked == true)
                {
                    plan.Done.Add(it.Id);
                    continue;
                }
                if (err != null) return (null, $"'{(title.Length > 0 ? title : it.Title)}': {err}");
                if (title.Length == 0) return (null, "제목이 빈 할 일이 있어요. (지우려면 ✕ 를 눌러 주세요)");
                DateTime? od = !string.IsNullOrEmpty(it.Due) ? T.ParseDate(it.Due) : null;
                string oc = string.IsNullOrEmpty(it.Category) ? null : it.Category;
                if (title != Squash(it.Title) || due != od || cat != oc)
                    plan.Update.Add((it.Id, title, due, cat));
            }
            return (plan, null);
        }

        void TodoSave()
        {
            if (!TodoAlive() || !todoLoaded || todoBusy) return;
            var (plan, err) = TodoPlanNow();
            if (err != null)
            {
                todoWarn.Text = err;
                return;
            }
            todoWarn.Text = "";
            if (plan.Count == 0)
            {
                todoStatus.Text = "바뀐 게 없어요";
                return;
            }
            if (plan.Delete.Count > 0)
            {
                var names = todoItems.Where(o => plan.Delete.Contains(o.Id)).Select(o => o.Title).ToList();
                string msg = $"지운 할 일 {names.Count}개를 Notion 에서도 지울까요? (휴지통으로 가요)\n\n"
                             + string.Join("\n", names.Take(8).Select(s => $"· {T.Cut(s, 40)}")) + (names.Count > 8 ? "\n..." : "");
                if (!Ui.AskYesNo(todoWin, "할 일 삭제", msg)) return;
            }
            todoStatus.Text = "Notion 에 저장하는 중...";
            TodoLock(true);
            GcalRun("todo_save", () => notion.SaveTodos(plan));
        }

        void UpdatePet(double now)
        {
            double dt = Math.Min(now - lastTick, 1.0);
            lastTick = now;
            if (IsDayOff(DateTime.Today)) dt = 0;  // 쉬는 날에는 배고픔·기분이 줄지 않음
            full = Math.Max(0, full - Cfg.FULL_DECAY * dt / Cfg.UNIT);
            mood = Math.Max(0, mood - Cfg.MOOD_DECAY * dt / Cfg.UNIT);
            if (now - lastSave > 30)
            {
                lastSave = now;
                SavePet();
            }
            if (now - lastWhine > Cfg.WHINE_MIN * Cfg.UNIT && pomoPhase != "focus" && bubbleUntil == 0 && dt > 0)
            {
                if (full < 30)
                {
                    lastWhine = now;
                    Say("배고파요...\n(우클릭 → 밥 주기)", 5);
                }
                else if (mood < 30)
                {
                    lastWhine = now;
                    Say("심심해요...\n(우클릭 → 놀아주기)", 5);
                }
            }
            foreach (var it in Items.ToList()) it.Update();
        }
    }
}

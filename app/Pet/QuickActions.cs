// 단축키: 할 일 빠른 추가·클로드에게 묻기 (Python 판 pet/quick_actions.py, daily_report.py 의 ask_claude)
using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MySecretary
{
    public partial class Pet
    {
        void UpdateHotkeys()
        {
            if (!hotkeys.Out.TryDequeue(out var name)) return;
            switch (name)
            {
                case "quick_todo": QuickTodo(); break;
                case "ask_claude": AskClaude(); break;
                case "toggle_hidden": ToggleHidden(); break;
                case "daily_report": DailyReport(); break;
            }
        }

        /// 클립보드의 글 (없거나 글이 아니면 '')
        static string ClipText(int limit)
        {
            try { return Clipboard.ContainsText() ? T.Cut(Clipboard.GetText().Trim(), limit) : ""; }
            catch (Exception) { return ""; }
        }

        /// 단축키로 여는 작은 창: 마우스 근처에 맨 앞으로 띄우고 입력할 수 있게 포커스를 가져옴
        DialogWindow ToolWindow(string title)
        {
            var d = new DialogWindow(title, 14, 12) { WindowStartupLocation = WindowStartupLocation.Manual };
            dialog = d;
            var (px, py) = Win32.Cursor();
            d.Mon = MonitorAt(px);  // 마우스가 있는 모니터 안에 띄움
            d.Left = Math.Max(d.Mon.L, px - 200) / S;
            d.Top = Math.Max(d.Mon.T, py - 60) / S;
            d.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) d.Close();
            };
            return d;
        }

        void ShowToolWindow(DialogWindow d, Control focus)
        {
            d.Show();
            d.UpdateLayout();
            double w = d.ActualWidth * S, h = d.ActualHeight * S;
            var m = d.Mon;
            double px = Math.Min(Math.Max(m.L, d.Left * S), m.R - w);
            double py = Math.Min(Math.Max(m.T, d.Top * S), m.B - h);
            d.Left = px / S;
            d.Top = py / S;
            d.Activate();  // 다른 프로그램을 쓰다가 단축키를 눌러도 바로 입력할 수 있게
            focus.Focus();
        }

        /// Ctrl+Alt+N: 할 일 빠른 추가. 복사해 둔 글이 있으면 미리 채워 둠
        void QuickTodo()
        {
            if (!notion.Connected)
            {
                Say("Notion 이 연결돼 있어야 할 일을 넣을 수 있어요.", 4);
                return;
            }
            var d = ToolWindow("할 일 빠른 추가 - Notion TODO");
            var f = d.Body;
            var form = new Ui.Form();
            f.Children.Add(form.G);
            var title = form.Add("할 일", Ui.Box(40));
            string clip = string.Join(" ", ClipText(300).Split((char[])null, StringSplitOptions.RemoveEmptyEntries));  // 여러 줄이면 한 줄로
            if (clip.Length > 0)
            {
                title.Text = T.Cut(clip, 120);
                title.SelectAll();
            }
            var due = Ui.Box(11);
            DatePick.Attach(due);
            void SetDue(int days) => due.Text = T.Iso(DateTime.Today.AddDays(days));
            form.Add("기한", Ui.Row(due,
                Ui.M(Ui.Btn("오늘", () => SetDue(0)), 6, 0, 3, 0), Ui.M(Ui.Btn("내일", () => SetDue(1)), 0, 0, 3, 0), Ui.Btn("지우기", () => due.Text = "")));
            var cat = form.Add("분류", Ui.Combo(new[] { "(없음)" }.Concat(Cfg.NOTION_TODO_CATEGORIES).ToArray(), "(없음)"));
            var warn = Ui.Warn();

            void Submit()
            {
                string t = title.Text.Trim();
                if (t.Length == 0)
                {
                    warn.Text = "할 일을 입력해 주세요.";
                    return;
                }
                DateTime? dv = null;
                if (due.Text.Trim().Length > 0)
                {
                    if (!DateTime.TryParseExact(due.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dd))
                    {
                        warn.Text = "기한은 2026-10-22 처럼 적거나 달력에서 골라 주세요.";
                        return;
                    }
                    dv = dd;
                }
                string c = cat.SelectedItem as string;
                d.Close();
                Say("Notion 에 넣는 중...", 3);
                GcalRun("todo_add", () => notion.AddTodo(t, dv, c == "(없음)" ? null : c));
            }

            var bottom = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var add = Ui.Btn("추가", Submit, 8);
            DockPanel.SetDock(add, Dock.Right);
            bottom.Children.Add(add);
            bottom.Children.Add(warn);
            f.Children.Add(bottom);
            f.Children.Add(Ui.M(Ui.Note("Enter: 추가 · Esc: 닫기 · 복사해 둔 글이 있으면 미리 채워져요"), 0, 6, 0, 0));
            title.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) Submit();
            };
            ShowToolWindow(d, title);
        }

        /// Ctrl+Alt+K: 짧게 적은 질문(+ 복사해 둔 글)을 Claude 새 대화로 넘김
        void AskClaude()
        {
            var d = ToolWindow("클로드에게 묻기");
            var f = d.Body;
            f.Children.Add(Ui.Lbl("무엇을 물어볼까요?", 10, true));
            var box = new TextBox
            {
                Width = 400, Height = 100, FontFamily = Theme.Font, FontSize = Theme.Pt(10), TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = true, Background = Theme.B(Theme.UI_FIELD), Foreground = Theme.B(Theme.UI_TEXT),
                BorderBrush = Theme.B(Theme.UI_LINE), Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(0, 4, 0, 6),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            };
            f.Children.Add(box);
            string clip = ClipText(5000);
            CheckBox attach = null;
            if (clip.Length > 0)
            {
                string flat = string.Join(" ", clip.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
                string preview = T.Cut(flat, 40) + (clip.Length > 40 ? "…" : "");
                attach = Ui.Check($"복사한 글 같이 보내기: {preview}", true);
                attach.FontSize = Theme.Pt(9);
                f.Children.Add(attach);
            }

            void Send()
            {
                string q = box.Text.Trim();
                if (attach?.IsChecked == true && clip.Length > 0)
                    q = q.Length > 0 ? $"{q}\n\n---\n{clip}" : clip;
                if (q.Length == 0) return;
                d.Close();
                OpenAppUrl(Cfg.CLAUDE_NEW_CHAT + Uri.EscapeDataString(T.Cut(q, 6000)));
                Say("클로드에게 물어봤어요!", 3);
            }

            var bottom = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var send = Ui.Btn("보내기", Send, 8);
            DockPanel.SetDock(send, Dock.Right);
            bottom.Children.Add(send);
            bottom.Children.Add(Ui.Note("Ctrl+Enter: 보내기 · Esc: 닫기"));
            f.Children.Add(bottom);
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    Send();
                    e.Handled = true;
                }
            };
            ShowToolWindow(d, box);
        }
    }
}

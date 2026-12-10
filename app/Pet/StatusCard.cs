// 우클릭 상태 카드 (Python 판 pet/status_card.py)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shapes;

namespace MySecretary
{
    public partial class Pet
    {
        const string CARD_LOW = "#d93025";
        // 배부름은 열매 주황, 기분은 볼터치 분홍, 친밀도는 하늘색 (비행 타입)
        static readonly (string key, string name, string color)[] CARD_BARS =
        {
            ("full", "배부름", "#cf8a48"), ("mood", "기분", "#c77790"), ("affection", "친밀도", Theme.UI_SKY),
        };

        OverlayWindow statusWin;
        bool cardMouse;
        double cardDrawn;
        (int w, int h)? cardSize;
        (int x, int y)? cardPos;
        TextBlock cardLv, cardMood, cardBallNote;
        StackPanel cardBody;
        FrameworkElement cardHead;
        Border cardBall;
        int cardBallTop;
        Grid cardInfo;
        string cardLinesSig;
        readonly Dictionary<string, (Rectangle fill, TextBlock val, string color, double bw)> cardBars = new();
        readonly List<(Border edge, TextBlock label)> cardBtns = new();

        /// 상태 카드: 배부름·기분·친밀도 막대 + 오늘 정보 + 바로 쓰는 버튼.
        /// 나몰빼미 옆에 뜨고, 다시 누르거나 카드 밖을 클릭하면 닫힘
        void ShowStatus()
        {
            if (statusWin != null)
            {
                CloseStatus();
                return;
            }
            var w = statusWin = new OverlayWindow(S, transparent: false) { SizeToContent = SizeToContent.WidthAndHeight };
            var f = cardBody = new StackPanel { Background = Theme.B(Theme.UI_BG) };
            var pad = new Border { Background = Theme.B(Theme.UI_BG), Padding = new Thickness(14, 12, 14, 12), Child = f };
            w.Content = new Border { Background = Theme.B(Theme.UI_LINE), Padding = new Thickness(1), Child = pad };  // 1px 테두리

            var head = new DockPanel { LastChildFill = false };
            var title = Ui.Lbl(species.Name, 11, true);
            title.Cursor = Cursors.Hand;
            title.MouseEnter += (s, e) => title.TextDecorations = TextDecorations.Underline;  // 눌러서 도감을 여는 글자
            title.MouseLeave += (s, e) => title.TextDecorations = null;
            title.MouseLeftButtonUp += (s, e) =>
            {
                CloseStatus();
                After(30, ShowCollection);
            };
            DockPanel.SetDock(title, Dock.Left);
            head.Children.Add(title);
            cardLv = Ui.Lbl("", 8, true, "white");
            cardLv.Background = Theme.B(Theme.UI_ACCENT);
            cardLv.Padding = new Thickness(6, 1, 6, 1);
            cardLv.Margin = new Thickness(6, 0, 0, 0);
            cardLv.VerticalAlignment = VerticalAlignment.Center;
            cardLv.Cursor = Cursors.Hand;
            cardLv.MouseLeftButtonUp += (s, e) => ToggleBallPreview();
            DockPanel.SetDock(cardLv, Dock.Left);
            head.Children.Add(cardLv);
            cardBall = null;  // 배지를 누르면 열리는 '다음 볼 미리보기'
            var close = Ui.Lbl("✕", 9, false, Theme.UI_SUB);
            close.Cursor = Cursors.Hand;
            close.Margin = new Thickness(10, 0, 0, 0);
            close.MouseLeftButtonUp += (s, e) => CloseStatus();
            DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close);
            cardMood = Ui.Lbl("", 9, false, Theme.UI_SUB);
            cardMood.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(cardMood, Dock.Right);
            head.Children.Add(cardMood);
            f.Children.Add(head);
            cardHead = head;

            var bars = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            for (int c = 0; c < 3; c++) bars.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            double bw = 160, bh = 8;
            cardBars.Clear();
            for (int r = 0; r < CARD_BARS.Length; r++)
            {
                var (key, name, color) = CARD_BARS[r];
                bars.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var lab = Ui.Lbl(name);
                lab.Width = 48;
                lab.Margin = new Thickness(0, 2, 0, 2);
                Grid.SetRow(lab, r);
                bars.Children.Add(lab);
                var fill = new Rectangle { Height = bh, Width = 0, Fill = Theme.B(color), HorizontalAlignment = HorizontalAlignment.Left };
                var track = new Border { Width = bw, Height = bh, Background = Theme.B(Theme.UI_TRACK), Margin = new Thickness(8, 0, 8, 0), Child = fill };
                Grid.SetRow(track, r);
                Grid.SetColumn(track, 1);
                bars.Children.Add(track);
                var val = Ui.Lbl("");
                val.Width = 40;
                val.TextAlignment = TextAlignment.Right;
                Grid.SetRow(val, r);
                Grid.SetColumn(val, 2);
                bars.Children.Add(val);
                cardBars[key] = (fill, val, color, bw);
            }
            f.Children.Add(bars);

            f.Children.Add(new Border { Height = 1, Background = Theme.B(Theme.UI_LINE), Margin = new Thickness(0, 10, 0, 8) });
            cardInfo = new Grid();
            cardInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            cardInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            f.Children.Add(cardInfo);
            cardLinesSig = null;

            cardBtns.Clear();
            var rows = new[]
            {
                new (string text, Action<FrameworkElement> act)[]
                {
                    ("밥 주기", _ => { Feed(); RefreshStatus(true); }),
                    ("놀아주기", _ => { Play(); RefreshStatus(true); }),
                    ("재우기", _ => { TogglePomo(); RefreshStatus(true); }),
                },
                new (string, Action<FrameworkElement>)[]
                {
                    ("일정·업무 ▾", b => PopupMenu(ScheduleMenu(), b)),  // 버튼 바로 아래에 메뉴를 띄움
                    ("설정·기타 ▾", b => PopupMenu(MoreMenu(), b)),
                },
            };
            for (int r = 0; r < rows.Length; r++)
            {
                var grid = new UniformGrid { Rows = 1, Columns = rows[r].Length, Margin = new Thickness(0, r == 0 ? 10 : 4, 0, 0) };
                for (int i = 0; i < rows[r].Length; i++)
                {
                    var (text, act) = rows[r][i];
                    var label = Ui.Lbl(text, 9);
                    label.TextAlignment = TextAlignment.Center;
                    label.Padding = new Thickness(0, 3, 0, 3);
                    label.Background = Theme.B(Theme.UI_BG);
                    var edge = new Border
                    {
                        Background = Theme.B(Theme.UI_LINE), Padding = new Thickness(1), Child = label, Cursor = Cursors.Hand,
                        Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0),
                    };
                    // 누른 버튼에서 손을 뗄 때 실행 (누르는 순간 메뉴를 띄우면 손을 떼면서 바로 닫힐 수 있음)
                    edge.MouseLeftButtonUp += (s, e) => act(edge);
                    edge.MouseEnter += (s, e) => label.Background = Theme.B(Theme.UI_HOVER);
                    edge.MouseLeave += (s, e) => label.Background = Theme.B(Theme.UI_BG);
                    grid.Children.Add(edge);
                    cardBtns.Add((edge, label));
                }
                f.Children.Add(grid);
            }

            w.ShowNA();
            RefreshStatus(true);
            PlaceStatus();
            cardMouse = Win32.MouseDown();  // 메뉴를 누르던 클릭을 '카드 밖 클릭'으로 잘못 읽지 않게
            Restack();
            if (HasScheduleSource && T.Now() - todayAt > 300)
                GcalRun("status_today", () => GatherToday());
        }

        void CloseStatus()
        {
            if (statusWin != null)
            {
                statusWin.Close();
                statusWin = null;
                cardSize = null;
                cardBall = null;
            }
        }

        /// 상태 카드의 'Lv · 볼 이름' 배지를 누르면 모든 볼을 보여 주고 (얻은 볼은 눌러서 고름), 다시 누르면 접음
        void ToggleBallPreview()
        {
            if (statusWin == null || !hasBall) return;  // 볼이 없는 캐릭터는 보여 줄 볼이 없음
            if (cardBall != null)
            {
                cardBody.Children.Remove(cardBall);
                cardBall = null;
            }
            else
            {
                BuildBallPicker();
            }
            PlaceStatus();
        }

        /// 볼 고르기 칸: 얻은 볼은 눌러서 바꾸고 (지금 볼은 테두리), 아직 못 얻은 볼은 흐리게 '?' 와 필요한 레벨
        void BuildBallPicker()
        {
            var grid = new UniformGrid { Columns = 4, HorizontalAlignment = HorizontalAlignment.Center };
            var box = new StackPanel();
            box.Children.Add(grid);
            cardBall = new Border { Background = Theme.B(Theme.UI_HOVER), Padding = new Thickness(8), Margin = new Thickness(0, 8, 0, 0), Child = box };
            cardBody.Children.Insert(cardBody.Children.IndexOf(cardHead) + 1, cardBall);
            int cur = BallTier(), topT = BallUnlocked();
            int d = (int)(34 * S);
            cardBallTop = topT;
            for (int i = 0; i < BALL_TIERS.Length; i++)
            {
                var (need, name) = BALL_TIERS[i];
                bool sel = i == cur;
                var cell = new StackPanel();
                var frameB = new Border
                {
                    BorderBrush = Theme.B(Theme.UI_TEXT), BorderThickness = new Thickness(sel ? 2 : 0),
                    Padding = new Thickness(2), Margin = new Thickness(3), Child = cell,
                };
                var cv = new Painter(S);
                cv.SetSizePx(d + 6, d + 6);
                cv.HorizontalAlignment = HorizontalAlignment.Center;
                cell.Children.Add(cv);
                if (i <= topT)
                {
                    DrawBall(c: cv, tier: i, r: d / 2.0, w: d + 6, zroom: 3);
                    var label = Ui.Lbl(name, 8, sel);
                    label.HorizontalAlignment = HorizontalAlignment.Center;
                    cell.Children.Add(label);
                    int tier = i;
                    frameB.Cursor = Cursors.Hand;
                    frameB.Background = Theme.B(Theme.UI_HOVER);  // 빈 곳도 눌리게
                    frameB.MouseLeftButtonUp += (s, e) => ChooseBall(tier);
                }
                else  // 아직 못 얻은 볼
                {
                    cv.Oval(3, 3, d + 3, d + 3, "#d8d8d8", "#b5b5b5", 2);
                    cv.Text(d / 2.0 + 3, d / 2.0 + 3, "?", 12, true, "#9a9a9a");
                    var label = Ui.Lbl($"Lv.{need}", 8, false, Theme.UI_SUB);
                    label.HorizontalAlignment = HorizontalAlignment.Center;
                    cell.Children.Add(label);
                }
                grid.Children.Add(frameB);
            }
            cardBallNote = Ui.Lbl("", 9, false, Theme.UI_SUB);
            cardBallNote.Margin = new Thickness(0, 6, 0, 0);
            cardBallNote.HorizontalAlignment = HorizontalAlignment.Center;
            box.Children.Add(cardBallNote);
            UpdateBallNote();
        }

        void ChooseBall(int tier)
        {
            PickBall(tier);
            if (cardBall != null)  // 고른 볼에 테두리가 가도록 다시 그림
            {
                cardBody.Children.Remove(cardBall);
                BuildBallPicker();
            }
            RefreshStatus(true);
            PlaceStatus();
        }

        void UpdateBallNote()
        {
            if (cardBall == null) return;
            if (BallUnlocked() != cardBallTop)  // 그사이 새 볼을 얻으면 칸을 다시 그림
            {
                cardBody.Children.Remove(cardBall);
                BuildBallPicker();
                PlaceStatus();
                return;
            }
            int nxt = BallUnlocked() + 1;
            string text;
            if (nxt >= BALL_TIERS.Length)
                text = "볼을 모두 모았어요!";
            else
            {
                double need = (BALL_TIERS[nxt].level - 1) * 10 - affection;
                text = $"친밀도 {Math.Max(1, (int)Math.Ceiling(need))} 더 올리면 {BALL_TIERS[nxt].name}을 얻어요";
            }
            if (nxt > 1) text = "얻은 볼을 눌러서 골라요 · " + text;
            cardBallNote.Text = text;
        }

        /// 나몰빼미 오른쪽에 (자리가 없으면 왼쪽에), 아랫변을 나몰빼미 발에 맞춰 띄움. 나몰빼미를 따라다님
        void PlaceStatus(bool resized = true)
        {
            var w = statusWin;
            if (w == null) return;
            if (resized || cardSize == null)
            {
                w.UpdateLayout();
                cardSize = ((int)Math.Round(w.ActualWidth * S), (int)Math.Round(w.ActualHeight * S));
                cardPos = null;
            }
            var (cw, ch) = cardSize.Value;
            int gap = (int)(8 * S);
            int px = (int)(x + W + gap);
            if (px + cw > monRight)  // 지금 모니터 안에 들어오게
                px = (int)(x - cw - gap);
            px = (int)Math.Max(monLeft, Math.Min(px, monRight - cw));
            int py = (int)Math.Max(top, Math.Min((int)(y + H - ch), bottom - ch));
            if (cardPos != (px, py))
            {
                cardPos = (px, py);
                w.MovePx(px, py);
            }
        }

        /// 상태 카드가 떠 있으면: 1초마다 수치를 새로 그리고, 카드·나몰빼미 밖을 클릭하면 닫음
        void UpdateStatus(double now)
        {
            if (statusWin == null) return;
            bool down = Win32.MouseDown();
            var (px, py) = Win32.Cursor();
            var rc = Win32.WindowRectPx(statusWin.Hwnd);
            bool inCard = rc != null && rc.Value.L <= px && px < rc.Value.R && rc.Value.T <= py && py < rc.Value.B;
            if (down && !cardMouse && !menuOpen)
            {
                bool inPet = x <= px && px < x + W && y <= py && py < y + H;
                if (!inCard && !inPet)
                {
                    cardMouse = down;
                    CloseStatus();
                    return;
                }
            }
            cardMouse = down;
            if (now - cardDrawn >= 1) RefreshStatus();
            // 나몰빼미를 따라가되, 마우스가 카드 위에 있거나 메뉴가 열려 있으면 버튼이 움직이지 않게 멈춤
            if (statusWin != null && !inCard && !menuOpen)
                PlaceStatus(false);
        }

        void RefreshStatus(bool force = false)
        {
            if (statusWin == null) return;
            cardDrawn = T.Now();
            cardLv.Text = hasBall ? $"Lv.{Level()} · {BALL_TIERS[BallTier()].name} ▾" : $"Lv.{Level()}";
            UpdateBallNote();
            cardMood.Text = StatusSummary();
            foreach (var (key, (fill, val, color, bw)) in cardBars)
            {
                double frac;
                string text, fc;
                if (key == "affection")  // 다음 레벨까지 (10 마다 한 레벨)
                {
                    double part = affection % 10;
                    frac = part / 10;
                    text = $"{(int)part}/10";
                    fc = color;
                }
                else
                {
                    double v = key == "full" ? full : mood;
                    bool low = v <= (key == "full" ? Cfg.HUNGRY_AT : Cfg.GRUMPY_AT);
                    frac = v / 100;
                    text = ((int)v).ToString();
                    fc = low ? CARD_LOW : color;
                }
                fill.Width = Math.Round(bw * Math.Max(0, Math.Min(1, frac)));
                fill.Fill = Theme.B(fc);
                val.Text = text;
            }
            cardBtns[2].label.Text = pomoPhase == "focus" ? "깨우기" : "재우기";
            var lines = StatusLines();
            string sig = string.Join("\n", lines.Select(l => l.name + "\t" + l.text));
            if (force || sig != cardLinesSig)
            {
                cardLinesSig = sig;
                cardInfo.Children.Clear();
                cardInfo.RowDefinitions.Clear();
                for (int r = 0; r < lines.Count; r++)
                {
                    var (name, text, action) = lines[r];
                    cardInfo.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var n = Ui.Lbl(name, 9, false, Theme.UI_SUB);
                    n.Margin = new Thickness(0, 1, 10, 1);
                    Grid.SetRow(n, r);
                    cardInfo.Children.Add(n);
                    var v = Ui.Lbl(text, 9);
                    v.Margin = new Thickness(0, 1, 0, 1);
                    Grid.SetRow(v, r);
                    Grid.SetColumn(v, 1);
                    cardInfo.Children.Add(v);
                    if (action != null)
                    {
                        v.Cursor = Cursors.Hand;
                        v.MouseLeftButtonUp += (s, e) => action();
                        v.MouseEnter += (s, e) => v.Foreground = Theme.B(Theme.UI_SKY);
                        v.MouseLeave += (s, e) => v.Foreground = Theme.B(Theme.UI_TEXT);
                    }
                }
                PlaceStatus();  // 줄 수나 길이가 바뀌면 크기가 바뀜
            }
        }

        string StatusSummary()
        {
            if (pomoPhase == "focus") return "쿨쿨 자는 중";
            if (IsDayOff(DateTime.Today)) return "쉬는 날 · 수치 그대로";
            if (full <= Cfg.HUNGRY_AT) return "배고파요";
            if (mood <= Cfg.GRUMPY_AT) return "심심해서 삐졌어요";
            if (full >= 70 && mood >= 70) return "기분 최고예요";
            return "평온해요";
        }

        /// 상태 카드의 오늘 정보: [(이름, 내용, 누르면 할 일)]
        List<(string name, string text, Action action)> StatusLines()
        {
            var lines = new List<(string, string, Action)>();
            if (HasScheduleSource)
            {
                if (todayData == null)
                    lines.Add(("다음 일정", "불러오는 중...", null));
                else
                {
                    var (events, todos) = todayData.Value;
                    lines.Add(("다음 일정", NextEventText(events), ShowAgenda));
                    if (todos != null)
                    {
                        string today = T.TodayIso();
                        int late = todos.Count(t => t.Due != null && string.CompareOrdinal(t.Due, today) < 0);
                        int due = todos.Count(t => t.Due == today);
                        string extra = string.Join(", ", new[] { due > 0 ? $"오늘 마감 {due}" : "", late > 0 ? $"기한 지남 {late}" : "" }.Where(s => s.Length > 0));
                        lines.Add(("할 일", $"{todos.Count}개 남음" + (extra.Length > 0 ? $" ({extra})" : ""),
                            notion.Connected ? TodoWindow : null));
                    }
                }
            }
            if (pomoPhase != null)
            {
                int left = Math.Max(0, (int)Math.Ceiling((pomoEnd - T.Now()) / Cfg.UNIT));
                lines.Add(("재우기", pomoPhase == "focus" ? $"자는 중 · {left}분 남음" : $"쉬는 시간 · {left}분 남음", null));
            }
            else
            {
                lines.Add(("재우기", $"오늘 {PomoToday()}번 재웠어요", null));
            }
            return lines;
        }

        static string NextEventText(List<CalEvent> events)
        {
            var now = DateTime.Now;
            string Tag(CalEvent ev) => ev.Source == "notion" ? "[팀] " : "";
            var timed = new List<(DateTime s, DateTime e, CalEvent ev)>();
            foreach (var ev in events)
            {
                if (ev.AllDay) continue;
                var s = T.LocalTime(ev.Start);
                var e = !string.IsNullOrEmpty(ev.End) ? T.LocalTime(ev.End) : s;
                if (e > now) timed.Add((s, e, ev));
            }
            if (timed.Count > 0)
            {
                var (s, e, ev) = timed.OrderBy(t => t.s).First();
                if (s <= now) return $"지금 {Tag(ev)}{T.Cut(ev.Summary, 18)} (~{T.Hm(e)})";
                return $"{T.Hm(s)} {Tag(ev)}{T.Cut(ev.Summary, 18)}";
            }
            var allDay = events.Where(ev => ev.AllDay).ToList();
            if (allDay.Count > 0)
            {
                string more = allDay.Count > 1 ? $" 외 {allDay.Count - 1}개" : "";
                return $"하루 종일 {Tag(allDay[0])}{T.Cut(allDay[0].Summary, 16)}{more}";
            }
            return events.Count > 0 ? "오늘 남은 일정이 없어요" : "오늘은 일정이 없어요";
        }

        void TogglePomo()
        {
            if (pomoPhase == "focus") PomoStop();
            else PomoStart();
        }

        int PomoToday() => pomoDay == T.TodayIso() ? pomoCount : 0;

        Item TargetItem() => Items.FirstOrDefault(it => !it.Dragging);

        void ReachItem(Item it)
        {
            StartVisit(Cfg.VISIT_PLAYED);  // 먹은 자리 주변에 잠시 있다가 볼로 돌아감
            it.Remove();
            bowlHideAt = T.Now() + 1.9;  // 다 먹으면 밥그릇이 사라짐 (먹는 시간 1.6초)
            SetState("eat", 1.6);
            if (!Gain(30, 5, 2))
                Say(R.Choice(new[] { "냠냠!", "맛있어요!", "열매 최고!" }), 1.6);
        }
    }
}

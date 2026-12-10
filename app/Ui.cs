// 창 색감 테마, 떠 있는 투명 창(OverlayWindow), 설정 창(DialogWindow), 작은 위젯 도구, 날짜 고르기 달력
// Python 판 mascot/ui.py 를 옮긴 것
using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

namespace MySecretary
{
    public static class Theme
    {
        // ---------- 창 색감: 풀·비행 타입 (새잎 연두 바탕 + 숲 초록 + 하늘색) ----------
        public const string UI_BG = "#e6ece0";      // 바탕 (차분한 세이지)
        public const string UI_FIELD = "#f1f4ec";   // 입력 칸·목록 바탕
        public const string UI_LINE = "#a7b99b";    // 테두리·구분선
        public const string UI_TEXT = "#1f3324";    // 글자 (짙은 숲색)
        public const string UI_SUB = "#566f59";     // 설명 글자
        public const string UI_HOVER = "#d6e0cc";   // 버튼 바탕
        public const string UI_PRESS = "#c3d2b6";   // 버튼 누를 때·메뉴 고를 때
        public const string UI_ACCENT = "#4b8455";  // 선택한 것·레벨 배지 (풀 타입 초록)
        public const string UI_SKY = "#6a97b8";     // 두 번째 강조색 (비행 타입 하늘색)
        public const string UI_TRACK = "#d0dbc6";   // 상태 카드 막대의 빈 부분
        public const string WARN = "#d93025";

        public static readonly FontFamily Font = new("Malgun Gothic");

        public static SolidColorBrush B(string c) => Painter.Brush(c);

        /// tkinter 글자 크기(pt) → WPF 크기
        public static double Pt(double pt) => pt * 96 / 72;
    }

    /// 작은 참/거짓 값 (tk.BooleanVar 대신). 바뀌면 Changed
    public class BoolVar
    {
        bool v;
        public event Action Changed;
        public BoolVar(bool value) { v = value; }
        public bool Get() => v;
        public void Set(bool value)
        {
            if (v == value) return;
            v = value;
            Changed?.Invoke();
        }
    }

    /// 테두리 없이 떠 있는 '항상 위' 창. 위치·크기는 실제 픽셀로 다룸. 누르거나 띄워도 다른 창의 포커스를 빼앗지 않음
    public class OverlayWindow : Window
    {
        public IntPtr Hwnd { get; private set; }
        public readonly double S;

        public OverlayWindow(double s, bool transparent = true)
        {
            S = s;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            ShowActivated = false;
            AllowsTransparency = transparent;
            Background = transparent ? Brushes.Transparent : Theme.B(Theme.UI_LINE);
            UseLayoutRounding = true;
            Left = -32000;
            Top = -32000;
            Hwnd = new WindowInteropHelper(this).EnsureHandle();
            int ex = Win32.GetWindowLong(Hwnd, Win32.GWL_EXSTYLE);
            Win32.SetWindowLong(Hwnd, Win32.GWL_EXSTYLE, ex | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE);
        }

        public void MovePx(int x, int y)
            => Win32.SetWindowPos(Hwnd, IntPtr.Zero, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);

        public void SizePx(int w, int h)
        {
            Width = w / S;
            Height = h / S;
        }

        public void ShowNA()
        {
            if (!IsVisible) Show();
        }

        /// 창 크기 (실제 픽셀)
        public (int w, int h) SizeNowPx()
        {
            UpdateLayout();
            var r = Win32.WindowRectPx(Hwnd);
            if (r != null && IsVisible) return (r.Value.R - r.Value.L, r.Value.B - r.Value.T);
            return ((int)Math.Round(ActualWidth * S), (int)Math.Round(ActualHeight * S));
        }

        public (int x, int y) PosPx()
        {
            var r = Win32.WindowRectPx(Hwnd);
            return r != null ? (r.Value.L, r.Value.T) : (0, 0);
        }
    }

    /// 설정·일정·할 일 같은 보통 창 (맨 위, 크기는 내용에 맞춤)
    public class DialogWindow : Window
    {
        public readonly StackPanel Body = new();
        public Area Mon;

        public DialogWindow(string title, double padX = 16, double padY = 12)
        {
            Title = title;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Theme.B(Theme.UI_BG);
            FontFamily = Theme.Font;
            FontSize = Theme.Pt(10);
            Foreground = Theme.B(Theme.UI_TEXT);
            UseLayoutRounding = true;
            Body.Margin = new Thickness(padX, padY, padX, padY);
            Content = Body;
            Language = XmlLanguage.GetLanguage("ko-KR");
            ContentRendered += (s, e) => Activate();  // 다른 프로그램을 쓰다가 열어도 바로 입력할 수 있게
        }
    }

    /// 위젯 만들기 도구 (모두 같은 색감)
    public static class Ui
    {
        public static TextBlock Lbl(string text, double pt = 10, bool bold = false, string fg = Theme.UI_TEXT)
            => new()
            {
                Text = text,
                FontFamily = Theme.Font,
                FontSize = Theme.Pt(pt),
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                Foreground = Theme.B(fg),
                TextWrapping = TextWrapping.NoWrap,
            };

        public static TextBlock Note(string text) => Lbl(text, 9, false, Theme.UI_SUB);

        public static TextBlock Warn() => Lbl("", 9, false, Theme.WARN);

        public static TextBlock Link(string text, Action click)
        {
            var t = Lbl(text, 10, false, "#1a73e8");
            t.Cursor = Cursors.Hand;
            t.MouseLeftButtonUp += (s, e) => click();
            return t;
        }

        public static Button Btn(string text, Action click, double minChars = 0)
        {
            var b = new Button
            {
                Content = text,
                FontFamily = Theme.Font,
                FontSize = Theme.Pt(10),
                Padding = new Thickness(8, 2, 8, 2),
                Background = Theme.B(Theme.UI_HOVER),
                BorderBrush = Theme.B(Theme.UI_LINE),
                Foreground = Theme.B(Theme.UI_TEXT),
                Cursor = Cursors.Hand,
                MinWidth = minChars > 0 ? minChars * 8 : 0,
            };
            if (click != null) b.Click += (s, e) => click();
            return b;
        }

        public static TextBox Box(int chars, string text = "")
            => new()
            {
                Text = text,
                Width = chars * 8 + 8,
                FontFamily = Theme.Font,
                FontSize = Theme.Pt(10),
                Background = Theme.B(Theme.UI_FIELD),
                Foreground = Theme.B(Theme.UI_TEXT),
                BorderBrush = Theme.B(Theme.UI_LINE),
                Padding = new Thickness(2),
                VerticalContentAlignment = VerticalAlignment.Center,
            };

        public static PasswordBox Pw(int chars)
            => new()
            {
                Width = chars * 8 + 8,
                FontFamily = Theme.Font,
                FontSize = Theme.Pt(10),
                Background = Theme.B(Theme.UI_FIELD),
                BorderBrush = Theme.B(Theme.UI_LINE),
                Padding = new Thickness(2),
                PasswordChar = '•',
            };

        public static CheckBox Check(string text, bool value)
            => new()
            {
                Content = text,
                IsChecked = value,
                FontFamily = Theme.Font,
                FontSize = Theme.Pt(10),
                Foreground = Theme.B(Theme.UI_TEXT),
                VerticalAlignment = VerticalAlignment.Center,
            };

        public static ComboBox Combo(string[] items, string selected)
        {
            var c = new ComboBox
            {
                FontFamily = Theme.Font,
                FontSize = Theme.Pt(9),
                Background = Theme.B(Theme.UI_HOVER),
                MinWidth = 90,
            };
            foreach (var it in items) c.Items.Add(it);
            c.SelectedItem = items.Contains(selected) ? selected : items[0];
            return c;
        }

        public static StackPanel Row(params UIElement[] xs)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var x in xs) p.Children.Add(x);
            return p;
        }

        public static Border Sep() => new() { Height = 1, Background = Theme.B(Theme.UI_LINE), Margin = new Thickness(0, 10, 0, 10) };

        public static T M<T>(T e, double l, double t, double r, double b) where T : FrameworkElement
        {
            e.Margin = new Thickness(l, t, r, b);
            return e;
        }

        /// 이름표 + 입력 칸 줄을 쌓는 표 (tkinter grid 의 '이름 | 칸' 모양)
        public class Form
        {
            public readonly Grid G = new();
            int rows;

            public Form()
            {
                G.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                G.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            }

            public T Add<T>(string label, T widget) where T : FrameworkElement
            {
                G.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var l = Lbl(label);
                l.HorizontalAlignment = HorizontalAlignment.Right;
                l.VerticalAlignment = VerticalAlignment.Center;
                l.Margin = new Thickness(0, 3, 8, 3);
                Grid.SetRow(l, rows);
                G.Children.Add(l);
                widget.Margin = new Thickness(0, 3, 0, 3);
                widget.HorizontalAlignment = HorizontalAlignment.Left;
                Grid.SetRow(widget, rows);
                Grid.SetColumn(widget, 1);
                G.Children.Add(widget);
                rows++;
                return widget;
            }
        }

        /// 메뉴 (상태 카드의 '일정·업무', '설정·기타')
        public static ContextMenu Menu()
            => new()
            {
                FontFamily = Theme.Font,
                FontSize = Theme.Pt(10),
                Background = Theme.B(Theme.UI_BG),
                Foreground = Theme.B(Theme.UI_TEXT),
                BorderBrush = Theme.B(Theme.UI_LINE),
            };

        public static MenuItem Cmd(ItemsControl m, string label, Action a)
        {
            var it = new MenuItem { Header = label };
            it.Click += (s, e) => a();
            m.Items.Add(it);
            return it;
        }

        public static MenuItem CheckCmd(ItemsControl m, string label, BoolVar v, Action after = null)
        {
            var it = new MenuItem { Header = label, IsCheckable = true, IsChecked = v.Get(), StaysOpenOnClick = false };
            it.Click += (s, e) =>
            {
                v.Set(it.IsChecked);
                after?.Invoke();
            };
            m.Items.Add(it);
            return it;
        }

        public static MenuItem Sub(ItemsControl m, string label)
        {
            var it = new MenuItem { Header = label };
            m.Items.Add(it);
            return it;
        }

        public static void SepItem(ItemsControl m) => m.Items.Add(new Separator());

        public static bool AskYesNo(Window owner, string title, string msg)
            => MessageBox.Show(owner, msg, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    /// 날짜 칸을 누르면 그 바로 아래에 뜨는 작은 달력. 날짜를 누르면 칸에 들어가고 닫힘
    public static class DatePick
    {
        public static void Attach(TextBox box, Action<DateTime> onPick = null)
        {
            box.Cursor = Cursors.Hand;
            box.PreviewMouseLeftButtonDown += (s, e) =>
            {
                Open(box, onPick);
                e.Handled = true;
            };
        }

        public static void Open(TextBox box, Action<DateTime> onPick)
        {
            DateTime sel = DateTime.TryParseExact(box.Text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? d : DateTime.Today;
            var cal = new System.Windows.Controls.Calendar
            {
                FirstDayOfWeek = DayOfWeek.Sunday,
                DisplayDate = sel,
                SelectedDate = sel,
                IsTodayHighlighted = true,
                Language = XmlLanguage.GetLanguage("ko-KR"),
                Background = Theme.B("white"),
            };
            var pop = new Popup
            {
                PlacementTarget = box,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = new Border { BorderBrush = Theme.B("#9aa4b2"), BorderThickness = new Thickness(1), Child = cal },
            };
            cal.SelectedDatesChanged += (s, e) =>
            {
                if (cal.SelectedDate is DateTime picked)
                {
                    box.Text = T.Iso(picked);
                    onPick?.Invoke(picked);
                    pop.IsOpen = false;
                    Mouse.Capture(null);  // 달력이 잡고 있던 마우스를 놓아 다음 클릭이 바로 먹히게
                }
            };
            cal.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) pop.IsOpen = false;
            };
            pop.IsOpen = true;
        }
    }
}

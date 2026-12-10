// Windows 화면·창 도구: 모니터 영역, 다른 앱 창 찾기, 항상 위 순서, 입력 유휴 시간, 전역 단축키
// Python 판 mascot/winapi.py 를 옮긴 것
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MySecretary
{
    public readonly record struct Area(int L, int T, int R, int B);

    /// 올라설 수 있는 창 윗변 구간
    public readonly record struct Platform(IntPtr Hwnd, double L, double R, double Y);

    public static class Win32
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int l, t, r, b; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [StructLayout(LayoutKind.Sequential)]
        struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam; public uint time; public POINT pt; }

        delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RECT rc, IntPtr lp);
        delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lp);

        [DllImport("user32.dll")] static extern bool SystemParametersInfoW(uint action, uint param, ref RECT r, uint winIni);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr lp);
        [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr hMon, ref MONITORINFO mi);
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO lii);
        [DllImport("kernel32.dll")] static extern uint GetTickCount();
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern int GetMessageW(out MSG msg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT r, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int v, int size);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lp);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] public static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] public static extern int SetWindowLong(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")] static extern int GetWindowTextLengthW(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(IntPtr hwnd, StringBuilder sb, int max);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder sb, ref uint size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern uint GetDpiForSystem();

        public static readonly IntPtr HWND_TOPMOST = new(-1);
        public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;

        /// 화면 배율 (100% = 1.0). Python 판 S 와 같음
        public static double SystemScale()
        {
            try { return GetDpiForSystem() / 96.0; }
            catch (Exception) { return 1.0; }
        }

        /// 주 모니터에서 작업 표시줄을 뺀 화면 영역
        public static Area? WorkArea()
        {
            var r = new RECT();
            try
            {
                if (SystemParametersInfoW(0x0030, 0, ref r, 0))
                    return new Area(r.l, r.t, r.r, r.b);
            }
            catch (Exception) { }
            return null;
        }

        /// 모니터마다 작업 표시줄을 뺀 영역 [(영역, 주 모니터인지)]. 실패하면 주 모니터만
        public static List<(Area area, bool primary)> MonitorAreas()
        {
            var outl = new List<(Area, bool)>();
            try
            {
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr hdc, ref RECT rc, IntPtr lp) =>
                {
                    var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                    if (GetMonitorInfoW(hMon, ref info))
                    {
                        var w = info.rcWork;
                        outl.Add((new Area(w.l, w.t, w.r, w.b), (info.dwFlags & 1) != 0));
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception)
            {
                outl.Clear();
            }
            if (outl.Count == 0)
            {
                var a = WorkArea();
                if (a != null) outl.Add((a.Value, true));
            }
            return outl;
        }

        /// 마지막으로 마우스·키보드를 건드린 뒤 지난 시간(초). 알 수 없으면 0
        public static double IdleSeconds()
        {
            try
            {
                var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
                if (GetLastInputInfo(ref info))
                    return unchecked(GetTickCount() - info.dwTime) / 1000.0;
            }
            catch (Exception) { }
            return 0.0;
        }

        public static bool MouseDown() => (GetAsyncKeyState(0x01) & 0x8000) != 0;

        public static (int x, int y) Cursor()
        {
            GetCursorPos(out var p);
            return (p.x, p.y);
        }

        /// '항상 위' 창들을 주어진 순서대로 쌓음. 마지막 창이 맨 앞에 보임
        public static void RaiseInOrder(IEnumerable<IntPtr> hwnds)
        {
            foreach (var h in hwnds)
            {
                if (h == IntPtr.Zero) continue;
                try { SetWindowPos(h, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE); }
                catch (Exception) { }
            }
        }

        // ---------- 다른 앱 창 위에 서기 ----------
        /// 보이는 창이면 화면에 실제로 보이는 테두리, 아니면 null
        public static Area? WinRect(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd) || IsIconic(hwnd))
                return null;
            // DWMWA_EXTENDED_FRAME_BOUNDS: 보이지 않는 크기조절 테두리를 뺀 실제 창 영역
            if (DwmGetWindowAttribute(hwnd, 9, out RECT r, Marshal.SizeOf<RECT>()) != 0)
                GetWindowRect(hwnd, out r);
            return new Area(r.l, r.t, r.r, r.b);
        }

        /// 위에서부터 아래 순서(z-order)로 화면에 보이는 앱 창 목록
        public static List<(IntPtr hwnd, Area rect, bool zoomed)> ListWindows()
        {
            uint ownPid = (uint)Environment.ProcessId;
            var wins = new List<(IntPtr, Area, bool)>();
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return true;
                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == ownPid) return true;
                DwmGetWindowAttribute(hwnd, 14, out int cloaked, 4);  // 다른 가상 데스크톱 등에 숨겨진 창
                if (cloaked != 0) return true;
                if ((GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return true;
                if (GetWindowTextLengthW(hwnd) == 0) return true;
                var rect = WinRect(hwnd);
                if (rect != null) wins.Add((hwnd, rect.Value, IsZoomed(hwnd)));
                return true;
            }, IntPtr.Zero);
            return wins;
        }

        /// 창을 만든 프로그램의 실행 파일 이름 (소문자, 예: 'claude.exe'). 모르면 ''
        public static string ProcessExe(IntPtr hwnd)
        {
            GetWindowThreadProcessId(hwnd, out uint pid);
            IntPtr h = OpenProcess(0x1000, false, pid);  // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return "";
            try
            {
                var sb = new StringBuilder(520);
                uint size = (uint)sb.Capacity;
                return QueryFullProcessImageNameW(h, 0, sb, ref size) ? Path.GetFileName(sb.ToString()).ToLowerInvariant() : "";
            }
            finally
            {
                CloseHandle(h);
            }
        }

        static string WindowText(IntPtr hwnd)
        {
            int n = GetWindowTextLengthW(hwnd);
            if (n == 0) return "";
            var sb = new StringBuilder(n + 1);
            GetWindowTextW(hwnd, sb, n + 1);
            return sb.ToString();
        }

        /// Claude 데스크톱 앱 창 (없으면 제목에 'Claude Code' 가 들어간 터미널 창). 최소화된 창도 찾음
        public static IntPtr FindClaudeWindow()
        {
            var app = new List<IntPtr>();
            var term = new List<IntPtr>();
            EnumWindows((hwnd, _) =>
            {
                if (!IsWindowVisible(hwnd) || (GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return true;
                string title = WindowText(hwnd);
                if (title.Length == 0) return true;
                if (ProcessExe(hwnd) == "claude.exe") app.Add(hwnd);
                else if (title.ToLowerInvariant().Contains("claude code")) term.Add(hwnd);
                return true;
            }, IntPtr.Zero);
            return app.Count > 0 ? app[0] : term.Count > 0 ? term[0] : IntPtr.Zero;
        }

        /// 그 프로그램(예: 'slack.exe')의 보이는 창 (최소화된 창도). 없으면 0
        public static IntPtr FindAppWindow(string exe)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((hwnd, _) =>
            {
                if (IsWindowVisible(hwnd) && GetWindowTextLengthW(hwnd) > 0
                    && (GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) == 0 && ProcessExe(hwnd) == exe)
                {
                    found = hwnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public static void BringToFront(IntPtr hwnd)
        {
            if (IsIconic(hwnd)) ShowWindow(hwnd, 9);  // SW_RESTORE
            SetForegroundWindow(hwnd);
        }

        /// 올라설 수 있는 창 윗변 구간. 더 위에 있는 창에 가려진 부분은 뺌
        public static List<Platform> FindPlatforms(Area area)
        {
            var wins = ListWindows();
            var plats = new List<Platform>();
            for (int i = 0; i < wins.Count; i++)
            {
                var (hwnd, rc, zoomed) = wins[i];
                int l = rc.L, t = rc.T, r = rc.R;
                if (zoomed || r - l < 120 || t < area.T + 60 || t > area.B - 20)
                    continue;
                var segs = new List<(double a, double z)> { (Math.Max(l, area.L), Math.Min(r, area.R)) };
                for (int k = 0; k < i; k++)
                {
                    var o = wins[k].rect;
                    if (o.T <= t && t <= o.B)
                    {
                        var next = new List<(double, double)>();
                        foreach (var (a, z) in segs)
                            foreach (var s in new[] { (a, Math.Min(z, o.L)), (Math.Max(a, o.R), z) })
                                if (s.Item2 > s.Item1) next.Add(s);
                        segs = next;
                    }
                }
                foreach (var (a, z) in segs)
                    if (z - a >= 60) plats.Add(new Platform(hwnd, a, z, t));
            }
            return plats;
        }

        public static bool IsZoomedWindow(IntPtr hwnd) => IsZoomed(hwnd);

        /// 마우스 클릭이 이 창을 통과해서 뒤에 있는 창·아이콘이 눌리게 함
        public static void MakeClickThrough(IntPtr hwnd)
        {
            try { SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_LAYERED); }
            catch (Exception) { }
        }

        public static Area? WindowRectPx(IntPtr hwnd) => GetWindowRect(hwnd, out var r) ? new Area(r.l, r.t, r.r, r.b) : null;

        public static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { }
        }
    }

    /// 어디서든 누르는 단축키(Ctrl+Alt+글자)를 Windows 에 등록하고, 눌리면 큐에 이름을 넣음.
    /// RegisterHotKey 는 메시지를 받는 스레드에서 해야 해서 따로 스레드를 둠
    public class HotkeyListener
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern int GetMessageW(out MSG msg, IntPtr hwnd, uint min, uint max);
        [StructLayout(LayoutKind.Sequential)]
        struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam; public uint time; public int x, y; }

        public readonly ConcurrentQueue<string> Out = new();
        public readonly List<string> Failed = new();

        public void Start()
        {
            var th = new Thread(Run) { IsBackground = true, Name = "hotkeys" };
            th.Start();
        }

        void Run()
        {
            var names = new Dictionary<int, string>();
            foreach (var (id, key, name) in Cfg.HOTKEYS)
            {
                // MOD_ALT | MOD_CONTROL | MOD_NOREPEAT
                if (RegisterHotKey(IntPtr.Zero, id, 0x0001 | 0x0002 | 0x4000, key))
                    names[id] = name;
                else
                    lock (Failed) Failed.Add($"Ctrl+Alt+{key}");
            }
            while (GetMessageW(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.message == 0x0312 && names.TryGetValue((int)msg.wParam, out var n))  // WM_HOTKEY
                    Out.Enqueue(n);
            }
        }
    }

    /// 프로그램이 두 번 켜지지 않게 막고, 두 번째로 켜면 이미 켜진 쪽에 알림 (Python 판과 같은 이름이라 둘이 같이 켜지지도 않음)
    public static class SingleInstance
    {
        public const string SINGLE_MUTEX = "Local\\secretary_single_instance";
        public const string WAKE_EVENT = "Local\\secretary_wake";
        static Mutex mutex;

        public static bool AlreadyRunning()
        {
            mutex = new Mutex(false, SINGLE_MUTEX, out bool created);
            if (created) return false;
            try
            {
                using var ev = EventWaitHandle.OpenExisting(WAKE_EVENT);
                ev.Set();
            }
            catch (Exception) { }
            return true;
        }
    }
}

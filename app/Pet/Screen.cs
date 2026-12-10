// 모니터·바닥 높이·상태 바꾸기 (Python 판 pet/screen.py)
using System;
using System.Collections.Generic;
using System.Linq;

namespace MySecretary
{
    public partial class Pet
    {
        List<Area> monitors = new();
        Area homeArea;                 // 주 모니터 (몬스터볼 집이 있는 곳)
        public double Left, Right;     // 모든 모니터를 합친 가로 범위 (여기까지 돌아다닐 수 있음)
        double vtop, vbottom;
        double monLeft, top, monRight, bottom;  // 지금 나몰빼미가 있는 모니터 (PickMonitor 가 매 틱 맞춤)

        /// 모니터들의 작업 영역을 읽음
        void UpdateArea()
        {
            var mons = Win32.MonitorAreas();
            if (mons.Count == 0)
                mons.Add((new Area(0, 0, (int)(System.Windows.SystemParameters.PrimaryScreenWidth * S),
                    (int)(System.Windows.SystemParameters.PrimaryScreenHeight * S)), true));
            monitors = mons.Select(m => m.area).ToList();
            homeArea = mons.FirstOrDefault(m => m.primary).area;
            if (!mons.Any(m => m.primary)) homeArea = monitors[0];
            Left = monitors.Min(m => m.L);
            Right = monitors.Max(m => m.R);
            vtop = monitors.Min(m => m.T);
            vbottom = monitors.Max(m => m.B);
            PickMonitor();
        }

        /// 가로 위치 x 가 들어 있는 모니터 영역 (사이에 빈틈이면 가장 가까운 모니터)
        Area MonitorAt(double px)
            => monitors.OrderBy(m => m.L <= px && px < m.R ? 0 : Math.Min(Math.Abs(px - m.L), Math.Abs(px - m.R))).First();

        /// 가로 위치 x 의 바닥 높이 (그 모니터의 작업 표시줄 위)
        public double FloorAt(double px) => MonitorAt(px).B;

        void PickMonitor()
        {
            var m = MonitorAt(x + W / 2.0);
            monLeft = m.L;
            top = m.T;
            monRight = m.R;
            bottom = m.B;
        }

        /// 걸어서 한 걸음 가면 바닥이 더 높은 모니터로 넘어가는지 (걸어서는 못 올라가니 돌아섬)
        bool BlockedAhead(double stepPx)
        {
            if (surface != IntPtr.Zero) return false;
            double nx = x + W / 2.0 + dir * stepPx;
            return FloorAt(nx) < bottom - 2;
        }

        double Ground() => bottom - foot;

        void SetState(string name, double secs = 0)
        {
            state = name;
            until = secs > 0 ? T.Now() + secs : 0;
        }
    }
}

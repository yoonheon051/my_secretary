// 날개 모양과 바닥에 떨어지는 열매(Item)
// Python 판 mascot/sprites.py 를 옮긴 것
using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace MySecretary
{
    public static class Wings
    {
        // 그림 모드의 왼쪽 날개 모양 (어깨 기준 좌표, 그림 높이 110px 기준).
        // 위쪽 바깥으로 뻗고, 바깥 끝은 깃털 세 갈래, 몸 쪽 아래에는 초록 깃털.
        // 부드러운 곡선(smooth)으로 그려서 깃털 끝은 둥글고, 같은 점을 두 번 적은 홈만 또렷하게 들어감.
        public static readonly (double x, double y)[] WING_SHAPE =
        {
            (6, -14), (-6, -30), (-22, -43),
            (-38, -50), (-46, -44),            // 맨 끝 깃털 (둥근 끝)
            (-38, -34), (-38, -34),            // 홈
            (-48, -30), (-48, -21),            // 두 번째 깃털
            (-37, -17), (-37, -17),            // 홈
            (-44, -10), (-38, -2),             // 세 번째 깃털
            (-22, 2), (-8, 7), (2, 9),
            (8, 5), (9, -3), (7, -10),         // 몸 위로 살짝 올라오는 둥근 뿌리
        };
        public static readonly (double x, double y)[] WING_GREEN =
        {
            (5, -3), (-6, -10), (-16, -12),
            (-22, -9),                         // 첫 번째 초록 깃털
            (-17, -5), (-17, -5),              // 홈
            (-25, -1), (-21, 4),               // 두 번째 초록 깃털
            (-13, 4), (-13, 4),                // 홈
            (-13, 8), (-5, 9),                 // 세 번째 초록 깃털
            (2, 8), (6, 4),
        };
        // 테두리를 그릴 점 구간 (몸 밖으로 나온 부분만)
        public static readonly (int first, int last) WING_SHAPE_EDGE = (1, 14);
        public static readonly (int first, int last) WING_GREEN_EDGE = (1, 11);
        // 날개 자세별로 펼친 각도 (도). 'up' 은 위로 활짝, 'mid' 는 옆으로 반쯤
        public static readonly Dictionary<string, double> WING_ANGLES = new() { ["up"] = 0, ["mid"] = -38 };
        public const double WING_SHOULDER = 5;  // 어깨가 몸 가장자리에서 안쪽으로 들어간 거리

        /// 날개 끝이 몸 가장자리에서 옆으로 가장 멀리 나가는 거리 (그림 높이 110px 기준)
        public static double Reach()
        {
            double far = 0;
            foreach (var deg in WING_ANGLES.Values)
            {
                double a = deg * Math.PI / 180, ca = Math.Cos(a), sa = Math.Sin(a);
                foreach (var shape in new[] { WING_SHAPE, WING_GREEN })
                    foreach (var (px, py) in shape)
                        far = Math.Max(far, -(px * ca - py * sa) - WING_SHOULDER);
            }
            return far;
        }
    }

    /// 밥그릇(또는 바닥)에 떨어지는 열매. 마우스로 집어 던질 수 있음
    public class Item
    {
        readonly Pet pet;
        public readonly int Size;
        public double X, Y, Vx, Vy;
        public double? RestY;  // 바닥 대신 멈출 높이(아랫면). 밥그릇에 떨어뜨린 열매면 밥그릇 안쪽 높이
        public bool InBowl;
        public bool Dragging;
        public readonly OverlayWindow Win;
        readonly Painter c;
        (double x, double y) grab;
        List<(double t, double x, double y)> trail = new();

        public Item(Pet pet, double x, double y, double? restY = null)
        {
            this.pet = pet;
            Size = (int)(20 * pet.S);
            X = x;
            Y = y;
            RestY = restY;
            InBowl = restY != null;
            Win = new OverlayWindow(pet.S);
            c = new Painter(pet.S);
            c.SetSizePx(Size, Size);
            Win.Content = c;
            Win.SizePx(Size, Size);
            c.MouseLeftButtonDown += (s, e) => { c.CaptureMouse(); OnPress(); };
            c.MouseMove += (s, e) => { if (Dragging) OnMotion(); };
            c.MouseLeftButtonUp += (s, e) => { c.ReleaseMouseCapture(); OnRelease(); };
            Draw();
            Place();
            Win.ShowNA();
            Place();
        }

        public double Ground() => (RestY ?? pet.FloorAt(X + Size / 2.0)) - Size;

        public bool NearGround() => !Dragging && Y >= Ground() - 30 * pet.S;

        void Draw()
        {
            double s = Size;
            c.Clear();
            double m = Math.Max(1, Size / 12);
            c.Oval(m, m * 3, s - m, s - m, "#3f7fd8", "#1f3f78", Math.Max(1, (int)m / 2 + 1));
            c.Oval(s * 0.3, s * 0.35, s * 0.45, s * 0.5, "#9cc4ff");
            c.Polygon(new[] { s * 0.5, m * 3.5, s * 0.75, 0, s * 0.85, m * 2 }, "#58b84f", "#2f7d32", 1, smooth: true);
        }

        void Place() => Win.MovePx((int)X, (int)Y);

        public void Update()
        {
            if (Dragging || (Vx == 0 && Vy == 0 && Y >= Ground()))
                return;  // 집고 있거나 멈춰 있으면 창을 옮길 필요 없음
            double S = pet.S;
            Vy += 0.8 * S;
            X += Vx;
            Y += Vy;
            if (X < pet.Left || X > pet.Right - Size)
            {
                X = Math.Min(Math.Max(X, pet.Left), pet.Right - Size);
                Vx = -Vx * 0.6;
            }
            if (Y >= Ground())
            {
                Y = Ground();
                Vx = Vy = 0;
            }
            Place();
        }

        public void Remove()
        {
            pet.Items.Remove(this);
            Win.Close();
        }

        void OnPress()
        {
            Dragging = true;
            var (mx, my) = Win32.Cursor();
            grab = (mx - X, my - Y);
            trail = new() { (T.Now(), X, Y) };
        }

        void OnMotion()
        {
            var (mx, my) = Win32.Cursor();
            X = mx - grab.x;
            Y = my - grab.y;
            double now = T.Now();
            trail.Add((now, X, Y));
            var keep = trail.FindAll(p => now - p.t < 0.1);
            trail = keep.Count > 0 ? keep : new() { trail[^1] };
            Place();
        }

        void OnRelease()
        {
            if (!Dragging) return;
            Dragging = false;
            RestY = null;
            InBowl = false;  // 밥그릇에서 꺼내 던지면 바닥으로 떨어짐
            var (t0, x0, y0) = trail[0];
            var (t1, x1, y1) = trail[^1];
            double dt = Math.Max(t1 - t0, 0.016);
            double lim = 35 * pet.S;
            Vx = Math.Max(-lim, Math.Min(lim, (x1 - x0) / dt * Cfg.TICK_MS / 1000));
            Vy = Math.Max(-lim, Math.Min(lim, (y1 - y0) / dt * Cfg.TICK_MS / 1000));
        }
    }
}

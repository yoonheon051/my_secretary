// 집(몬스터볼)·밥그릇·볼 연출 (Python 판 pet/ball_home.py)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace MySecretary
{
    public partial class Pet
    {
        OverlayWindow bowlWin, ballWin;
        Painter bowlCanvas, ballCanvas;
        bool bowlVisible, ballShown;
        double bowlHideAt;
        (int x, int y) bowlPos;
        double ballFloor, ballCx, ballCy, ballR, bowlS, bowlCx, bowlRest;
        int ballZroom;
        (int w, int h) ballSize;

        // ---------- 집: 바닥의 몬스터볼 (밥그릇은 밥 줄 때만 나타남) ----------
        void BuildHome()
        {
            // 밥그릇: 밥 줄 때만 보이는 작은 창 (나몰빼미보다 앞에 보여야 함)
            bowlWin = new OverlayWindow(S);
            bowlCanvas = new Painter(S);
            bowlWin.Content = bowlCanvas;
            // 몬스터볼 (나몰빼미의 둥지). 볼 위를 누르거나 끄는 동작은 나몰빼미에게 그대로 넘겨 주려고 클릭 통과는 아님
            ballWin = new OverlayWindow(S);
            ballCanvas = new Painter(S);
            ballWin.Content = ballCanvas;
            ballCanvas.MouseLeftButtonDown += (s, e) => { ballCanvas.CaptureMouse(); BallPress(); };
            ballCanvas.MouseMove += (s, e) => { if (ballCanvas.IsMouseCaptured) BallMotion(); };
            ballCanvas.MouseLeftButtonUp += (s, e) => { ballCanvas.ReleaseMouseCapture(); BallRelease(); };
            ballCanvas.MouseRightButtonUp += (s, e) => OnMenu();
            PlaceHome();
            Win32.MakeClickThrough(bowlWin.Hwnd);  // 밥그릇 뒤의 나몰빼미를 클릭할 수 있게
            ballShown = false;
            if (hasBall)  // 볼이 없는 캐릭터: 볼 창은 만들어 두기만 하고 숨김
            {
                ballWin.ShowNA();
                PlaceBall();
                ballShown = true;
            }
        }

        /// 화면 앞뒤 순서: 바닥의 열매 < 몬스터볼 < 나몰빼미 (볼로 들어가고 나오는 중엔 볼이 앞) < 밥그릇 < 밥그릇 속 열매 < 말풍선 < 설정 창
        void Restack()
        {
            if (menuOpen) return;  // 메뉴가 떠 있는 동안 건드리면 메뉴가 뒤로 숨을 수 있음
            var order = new List<IntPtr>();
            order.AddRange(Items.Where(it => !it.InBowl).Select(it => it.Win.Hwnd));
            if (!ballShown) order.Add(root.Hwnd);
            else if (ballFront) { order.Add(root.Hwnd); order.Add(ballWin.Hwnd); }
            else { order.Add(ballWin.Hwnd); order.Add(root.Hwnd); }
            if (bowlVisible) order.Add(bowlWin.Hwnd);
            order.AddRange(Items.Where(it => it.InBowl).Select(it => it.Win.Hwnd));
            if (bubbleUntil > 0) order.Add(bubble.Hwnd);
            if (statusWin != null) order.Add(statusWin.Hwnd);
            if (dialog != null && dialog.IsLoaded)
                order.Add(new System.Windows.Interop.WindowInteropHelper(dialog).Handle);
            Win32.RaiseInOrder(order);
        }

        const double BALL_HOME_X = 100;  // 볼 가운데가 주 모니터 왼쪽 끝에서 떨어진 거리 (px@100%)
        const double BOWL_SCALE = 0.7;   // 밥그릇 크기 배율
        const double BOWL_R = 26;        // 밥그릇 반지름 (그림 좌표)
        const double BOWL_GAP = 55;      // 볼 오른쪽 끝에서 밥그릇 가운데까지 (px@100%)
        const double EAT_DX = -58;       // 먹을 때 나몰빼미 중심이 밥그릇 가운데에서 왼쪽으로 떨어진 거리(px@100%)

        /// 주 모니터 왼쪽 아래 바닥에 몬스터볼과 (필요할 때 나타날) 밥그릇 자리를 정함
        void PlaceHome()
        {
            double x0 = homeArea.L, bse = homeArea.B;
            ballFloor = bse;
            ballCx = x0 + BALL_HOME_X * S;
            double s = bowlS = BOWL_SCALE * S;
            bowlCx = ballCx + BALL_D * S / 2 + BOWL_GAP * S;
            bowlRest = bse - 14 * s;  // 열매 아랫면이 밥그릇 안쪽에 쏙 들어가는 높이
            int bw = (int)((2 * BOWL_R + 8) * s), bh = (int)(35 * s);
            bowlCanvas.SetSizePx(bw, bh);
            bowlWin.SizePx(bw, bh);
            bowlPos = ((int)(bowlCx - bw / 2.0), (int)(bse - 32 * s));  // 그릇 바닥이 바닥에 닿게
            bowlWin.MovePx(bowlPos.x, bowlPos.y);
            DrawBowl();
            PlaceBall();
        }

        /// 밥 줄 때: 볼 오른쪽에 밥그릇이 나타남
        void ShowBowl()
        {
            bowlHideAt = T.Now() + 4;
            if (!bowlVisible)
            {
                bowlVisible = true;
                bowlWin.ShowNA();
                bowlWin.MovePx(bowlPos.x, bowlPos.y);
                Restack();
            }
        }

        void HideBowl()
        {
            bowlVisible = false;
            bowlWin.Hide();
        }

        /// 다 먹었거나 열매가 없어지면 밥그릇이 사라짐
        void UpdateBowl(double now)
        {
            if (bowlVisible && now >= bowlHideAt && !Items.Any(it => it.InBowl))
                HideBowl();
        }

        // ---------- 몬스터볼: 바닥에 놓인 나몰빼미의 둥지 ----------
        const double BALL_D = 72;  // 지름 (px@100%)
        static readonly (int z, int k)[] TRAVEL_SCALES = { (1, 1), (5, 6), (2, 3), (1, 2), (2, 5), (1, 3), (1, 4), (1, 6) };
        const double CLOSE_SEC = 0.22;    // 열린 볼이 닫히는 시간
        const double LID_OPEN = 22;       // 볼이 활짝 열린 정도의 기준값 (px@100%)
        const double LID_ANGLE = 1.1;     // 활짝 열렸을 때 뚜껑이 뒤로 젖혀지는 각 (rad, 약 63도)
        const double LID_TILT = 0.5;      // 열릴수록 위에서 내려다보는 각 (rad, 약 29도)
        const double CAPTURE_SEC = 1.0;   // 볼 속으로 빨려 들어가는 시간
        const double RELEASE_SEC = 1.2;   // 볼이 열리고 나몰빼미가 튀어나오는 시간 (앞 20% 는 볼만 열림)
        const double SHAKE_SEC = 1.7;     // 들어간 뒤 볼이 흔들리는 시간
        // 둥지에 앉은 것으로 치는 상태 (볼 앞쪽 흰 부분이 나몰빼미 몸 아래를 가림)
        static readonly string[] AT_BALL_STATES = { "idle", "sleep", "happy", "pet", "land", "toball", "capture", "release" };
        const double PERCH_LIFT = BALL_D - 8;  // 볼 위에 설 때 나몰빼미를 올리는 양 (px@100%)
        const double PERCH_SEC = 0.25;         // 볼 위로 오르내리는 데 걸리는 시간

        /// 친밀도 레벨로 얻은 가장 높은 볼 단계 번호
        int BallUnlocked(int? level = null)
        {
            int lv = level ?? Level();
            int best = 0;
            for (int i = 0; i < BALL_TIERS.Length; i++)
                if (lv >= BALL_TIERS[i].level || i == 0) best = i;
            return best;
        }

        /// 지금 쓰는 볼 단계 번호. 상태 카드에서 얻은 볼 중 하나를 골라 두었으면 그 볼
        int BallTier(int? level = null)
        {
            int topT = BallUnlocked(level);
            if (level == null && ballPick is int p && p >= 0 && p <= topT) return p;
            return topT;
        }

        /// 상태 카드에서 고른 볼로 바꿈 (얻은 볼만)
        void PickBall(int tier)
        {
            if (!(tier >= 0 && tier <= BallUnlocked()) || tier == BallTier()) return;
            ballPick = tier;
            ballSig = null;
            ballFx ??= new Fx { Kind = "flash", T0 = T.Now() };
            Say($"{BALL_TIERS[tier].name}로 바꿨어요!", 3);
            SavePet();
        }

        /// 바닥, 나몰빼미가 앉는 자리 (ballCx) 에 볼 창을 놓음
        void PlaceBall()
        {
            ballR = BALL_D * S / 2;
            int d = (int)(BALL_D * S);
            int pad = (int)(18 * S), zroom = (int)((LID_OPEN + 36) * S);  // 좌우 여유(빛줄기), 위쪽 여유(열린 뚜껑·빛줄기·zZ)
            int w = d + 2 * pad, h = zroom + d + 3;
            ballZroom = zroom;
            double bot = ballFloor;  // 작업 표시줄 바로 위 바닥에 놓임
            ballCy = bot - ballR;
            ballSize = (w, h);
            ballCanvas.SetSizePx(w, h);
            ballWin.SizePx(w, h);
            ballWin.MovePx((int)(ballCx - w / 2.0), (int)(bot - zroom - d));
            ballSig = null;
        }

        record Sprite(Img Img, double X, double Y, double W, double H, int Idx);

        static double Rad(double deg) => deg * Math.PI / 180;

        /// 몬스터볼 그리기.
        /// tilt 흔들림 각도(도), lid 뚜껑이 들린 높이(px), glow 버튼에 빨간 불, burst 열린 뒤 지난 시간(빛줄기), zstep zZ 개수-1.
        /// c·tier·r·w·zroom 을 주면 집의 볼 대신 그 판에 그 단계의 볼을 그림 (상태 카드의 미리보기)
        void DrawBall(double tilt = 0, double lid = 0, bool glow = false, double burst = -1, int zstep = -1,
                      Painter c = null, int? tier = null, double? r = null, double? w = null, double? zroom = null, Sprite sprite = null)
        {
            c ??= ballCanvas;
            double rr0 = r ?? ballR;
            double R0 = rr0;
            c.Clear();
            int t = tier ?? BallTier();
            var colors = BALL_COLORS[t];
            string topC = colors[0], markC = colors[1], shineC = colors[2], bandC = colors[3];
            string style = BALL_STYLES[t];
            string dark = "#1b1b1b";
            double lw = Math.Max(1, Math.Round(2 * S));
            string lowC = bandC != null ? "#e9e9e9" : "#f5f5f5";  // 아랫부분 색 (프리미어볼은 뚜껑과 구분되게 살짝 회색빛)
            double ww = w ?? ballSize.w;
            double zr = zroom ?? ballZroom;
            double cx = ww / 2 + tilt * 0.12 * S, cy = zr + R0;
            if (Math.Round(lid) == 0) lid = 0;  // 0.5px 도 안 열린 건 닫힌 것
            double cl = cy - lid;  // 뚜껑 중심의 높이
            double f = lid > 0 ? Math.Min(1.0, lid / (LID_OPEN * S)) : 0;  // 열린 정도 0~1
            if (f > 0)
            {
                DrawOpenBall(c, cx, cy, R0, f, topC, lowC, dark, lw, sprite, bandC, markC, style, shineC);
            }
            else
            {
                c.Arc(cx - R0, cy - R0, cx + R0, cy + R0, 180 + tilt, 180, "chord", lowC, dark, lw);  // 아래 흰 반구
                c.Arc(cx - R0, cl - R0, cx + R0, cl + R0, tilt, 180, "chord", topC, dark, lw);        // 위 뚜껑
                double ca = Math.Cos(Rad(tilt)), sa = Math.Sin(Rad(tilt));
                Point Rot(double dx, double dy) => new(cx + dx * ca + dy * sa, cl - dx * sa + dy * ca);  // 뚜껑 중심 기준 (위쪽이 -y)
                double rr = R0 - lw;

                void Band(double a0, double a1, double inner)  // 뚜껑 가장자리를 따라가는 띠 무늬
                {
                    c.Arc(cx - rr, cl - rr, cx + rr, cl + rr, a0 + tilt, a1 - a0, "pieslice", markC);
                    double ri = rr * inner;
                    c.Arc(cx - ri, cl - ri, cx + ri, cl + ri, a0 + tilt, a1 - a0, "pieslice", topC);
                }

                if (style == "super")  // 슈퍼볼: 파란 뚜껑 양옆의 빨간 띠
                {
                    Band(12, 44, 0.5);
                    Band(136, 168, 0.5);
                }
                else if (style == "hyper")  // 하이퍼볼: 검은 뚜껑에 노란 띠
                {
                    Band(10, 44, 0.6);
                    Band(136, 170, 0.6);
                    Band(72, 108, 0.68);
                }
                else if (style == "safari" && markC != null)  // 사파리볼: 황토 뚜껑에 초록·갈색 위장 무늬
                {
                    foreach (var (col, blob) in SafariBlobs((rr - lw * 0.5) / R0))
                        c.Polygon(blob.Select(p => Rot(p.X * R0, -p.Y * R0)).ToList(), SafariColor(col, markC, shineC), "", 1, true);
                    c.Arc(cx - R0, cl - R0, cx + R0, cl + R0, tilt, 180, "chord", "", dark, lw);  // 가장자리에 닿은 무늬 위로 테두리를 다시 그림
                }
                else if (style == "friend" && markC != null)  // 프렌드볼: 초록 뚜껑에 빨간 씨앗 다섯
                {
                    foreach (var (_, pts) in FriendSpots())
                        c.Polygon(pts.Select(p => Rot(p.X * R0, -p.Y * R0)).ToList(), markC);
                }
                else if (style == "level" && markC != null)  // 레벨볼: 검은 뚜껑의 아래쪽이 노란 띠, 위에 빨간 V
                {
                    c.Polygon(LevelBand(rr / R0).Select(p => Rot(p.X * R0, -p.Y * R0)).ToList(), markC);
                    c.Line(LEVEL_CHECK.Select(p => Rot(p.x * R0, -p.y * R0)).ToList(), shineC ?? "#e0352b",
                        Math.Max(2, Math.Round(LEVEL_CHECK_W * R0)), false, "round", "miter");
                }
                else if (style == "master")  // 마스터볼: 보라 뚜껑, 분홍 동그라미 둘과 M
                {
                    foreach (var sx in new[] { -1, 1 })
                    {
                        var p = Rot(sx * 0.62 * R0, -0.3 * R0);
                        c.Oval(p.X - 0.2 * R0, p.Y - 0.2 * R0, p.X + 0.2 * R0, p.Y + 0.2 * R0, markC, dark, 1);
                    }
                    var mpts = new[] { (-0.2, -0.34), (-0.2, -0.74), (0.0, -0.5), (0.2, -0.74), (0.2, -0.34) }
                        .Select(q => Rot(q.Item1 * R0, q.Item2 * R0)).ToList();
                    c.Line(mpts, markC, Math.Max(2, Math.Round(2.6 * S)), false, "round", "miter");
                }
                double a = Rad(tilt);
                double ddx = R0 * Math.Cos(a), ddy = -R0 * Math.Sin(a);
                double bw = lw + Math.Max(1, Math.Round(S));
                if (bandC != null)  // 프리미어볼: 검은 테두리 선 사이에 빨간 띠
                {
                    c.Line(new[] { cx - ddx, cy - ddy, cx + ddx, cy + ddy }, dark, bw + 2);
                    c.Line(new[] { cx - ddx, cy - ddy, cx + ddx, cy + ddy }, bandC, bw);
                }
                else
                {
                    c.Line(new[] { cx - ddx, cy - ddy, cx + ddx, cy + ddy }, dark, bw);  // 가운데 띠
                }
                if (lid <= 0)
                {
                    c.Oval(cx - R0 * 0.3, cy - R0 * 0.3, cx + R0 * 0.3, cy + R0 * 0.3, "#ffffff", bandC ?? dark, lw);
                    c.Oval(cx - R0 * 0.15, cy - R0 * 0.15, cx + R0 * 0.15, cy + R0 * 0.15,
                        glow ? "#ff6a5c" : "#e6e6e6", "#666666", 1);  // 버튼
                }
            }
            if (burst >= 0 && burst < 0.7)  // 열리거나 단계가 오를 때 위로 퍼지는 빛줄기
            {
                double ln = (5 + 9 * burst / 0.7) * S, r1 = R0 * (1.12 + 0.5 * f) + burst * 4 * S;
                double cyr = cy - 0.3 * R0 * f;
                for (int i = 0; i < 13; i++)
                {
                    double ang = Rad(-5 + i * 15);
                    c.Line(new[] { cx + r1 * Math.Cos(ang), cyr - r1 * Math.Sin(ang), cx + (r1 + ln) * Math.Cos(ang), cyr - (r1 + ln) * Math.Sin(ang) },
                        i % 2 == 1 ? "#ffd23f" : "#fff0a0", lw);
                }
            }
            for (int i = 0; i <= zstep; i++)  // 자는 동안 볼 위로 올라가는 zZ
                DrawZ(cx + (8 + i * 7) * S, zr - 4 * S - i * 7 * S, (6 + i * 2) * S, "#5b6b5d", c);
        }

        // 사파리볼 뚜껑의 위장 무늬: (색, 가운데 x, 가운데 y, 크기, 가로세로 비, 기울기°)
        // 색 0 = 무늬 색(초록), 1 = 세 번째 색(갈색), 2 = 작은 검은 점. 볼 반지름 기준 비율, 위가 +y. 모양이 매번 같게 고정
        static readonly (int col, double bx, double by, double s, double asp, double deg)[] SAFARI_SPOTS =
        {
            (0, -0.58, 0.42, 0.27, 1.5, 25), (0, 0.38, 0.66, 0.24, 1.6, -15), (0, 0.78, 0.18, 0.19, 1.3, 70),
            (0, -0.05, 0.10, 0.17, 1.8, -5), (0, -0.20, 0.92, 0.13, 1.6, 0),
            (1, -0.16, 0.56, 0.22, 1.7, -30), (1, 0.22, 0.30, 0.20, 1.5, 20), (1, -0.88, 0.12, 0.18, 1.2, 80),
            (1, 0.60, 0.42, 0.14, 1.4, -50),
            (2, -0.38, 0.22, 0.08, 1.4, 10), (2, 0.48, 0.12, 0.07, 1.5, -20), (2, 0.06, 0.80, 0.07, 1.3, 30),
            (2, -0.66, 0.70, 0.06, 1.2, 0),
        };
        static readonly double[] SAFARI_WOBBLE = { 1.0, 0.7, 1.18, 0.82, 1.1, 0.64, 1.2, 0.86, 1.04, 0.74 };
        const string SAFARI_DOT = "#3a2a1c";

        /// 사파리볼 얼룩 (볼 반지름 기준, 위가 +y). 뚜껑 밖으로 나간 점은 안쪽으로 당김
        static List<(int col, List<Point> pts)> SafariBlobs(double edge = 1.0)
        {
            var outl = new List<(int, List<Point>)>();
            int n = SAFARI_WOBBLE.Length;
            for (int i = 0; i < SAFARI_SPOTS.Length; i++)
            {
                var (col, bx, by, s, asp, deg) = SAFARI_SPOTS[i];
                double ca = Math.Cos(Rad(deg)), sa = Math.Sin(Rad(deg));
                var pts = new List<Point>();
                for (int kk = 0; kk < n; kk++)
                {
                    double wv = SAFARI_WOBBLE[(kk * 3 + i) % n];
                    double ux = s * asp * wv * Math.Cos(2 * Math.PI * kk / n), uy = s * wv * Math.Sin(2 * Math.PI * kk / n);
                    double px = bx + ux * ca - uy * sa, py = Math.Max(0.03, by + ux * sa + uy * ca);
                    double d = Math.Sqrt(px * px + py * py);
                    if (d > edge)
                    {
                        px = px * edge / d;
                        py = py * edge / d;
                    }
                    pts.Add(new Point(px, py));
                }
                outl.Add((col, pts));
            }
            return outl;
        }

        const double LEVEL_SPLIT = 0.42;  // 레벨볼: 뚜껑에서 노란 부분의 높이 (볼 반지름 기준)
        static readonly (double x, double y)[] LEVEL_CHECK = { (-0.27, 0.84), (0.0, 0.57), (0.27, 0.84) };
        const double LEVEL_CHECK_W = 0.15;  // V 의 굵기 (볼 반지름 기준)

        /// 레벨볼 뚜껑을 높이 LEVEL_SPLIT 에서 나눈 아래(노란 띠) 또는 위(검은 부분) 다각형 (볼 반지름 기준, 위가 +y)
        static List<Point> LevelBand(double edge = 1.0, bool topPart = false)
        {
            double a0 = Math.Asin(Math.Min(1.0, LEVEL_SPLIT / edge)) * 180 / Math.PI;
            List<Point> Arc(double b0, double b1) => Enumerable.Range(0, 9)
                .Select(i => new Point(edge * Math.Cos(Rad(b0 + (b1 - b0) * i / 8)), edge * Math.Sin(Rad(b0 + (b1 - b0) * i / 8)))).ToList();
            return topPart ? Arc(a0, 180 - a0) : Arc(0, a0).Concat(Arc(180 - a0, 180)).ToList();
        }

        // 프렌드볼 뚜껑 무늬: 빨간 씨앗 5개를 같은 간격(30°마다)으로, 뾰족한 끝이 볼 가운데를 향하게. 위가 +y
        static readonly double[] FRIEND_ANGLES = { 30, 60, 90, 120, 150 };
        const double FRIEND_DIST = 0.62;
        static readonly (double hl, double hw) FRIEND_SEED = (0.19, 0.12);

        /// 프렌드볼 씨앗 (볼 반지름 기준, 위가 +y). 물방울 모양, 뾰족한 끝이 가운데 쪽
        static List<(int col, List<Point> pts)> FriendSpots()
        {
            var outl = new List<(int, List<Point>)>();
            var (hl, hw) = FRIEND_SEED;
            int n = 24;
            foreach (var deg in FRIEND_ANGLES)
            {
                double ox = Math.Cos(Rad(deg)), oy = Math.Sin(Rad(deg));  // 바깥 방향
                double bx = ox * FRIEND_DIST, by = oy * FRIEND_DIST;
                var pts = new List<Point>();
                for (int kk = 0; kk < n; kk++)
                {
                    double t = 2 * Math.PI * kk / n;
                    double u = hl * Math.Cos(t), v = hw * Math.Sin(t) * Math.Pow(Math.Abs(Math.Sin(t / 2)), 1.2);  // t=0 이 뾰족한 끝
                    pts.Add(new Point(bx - u * ox - v * oy, by - u * oy + v * ox));
                }
                outl.Add((0, pts));
            }
            return outl;
        }

        static string SafariColor(int col, string markC, string shineC) => col switch { 0 => markC, 1 => shineC ?? markC, _ => SAFARI_DOT };

        static List<Point> Hull(IEnumerable<Point> input)  // 볼록 껍질 (반구의 화면 그림자)
        {
            var pts = input.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToList();
            List<Point> Half(IEnumerable<Point> seq)
            {
                var o = new List<Point>();
                foreach (var p in seq)
                {
                    while (o.Count >= 2 && (o[^1].X - o[^2].X) * (p.Y - o[^2].Y) - (o[^1].Y - o[^2].Y) * (p.X - o[^2].X) <= 0)
                        o.RemoveAt(o.Count - 1);
                    o.Add(p);
                }
                return o;
            }
            var lo = Half(pts);
            var up = Half(Enumerable.Reverse(pts));
            return lo.Take(lo.Count - 1).Concat(up.Take(up.Count - 1)).ToList();
        }

        /// 열린 볼: 노트북·캐스터네츠처럼 뒤쪽 경첩을 축으로 뚜껑이 뒤로 젖혀지고, 앞쪽이 벌어져 안쪽이 보임.
        /// f = 열린 정도 0~1. 볼 중심 기준 3D 좌표(y 위, z 보는 쪽)에서 계산해 화면 위쪽에서 살짝 내려다본 모습으로 그림
        void DrawOpenBall(Painter c, double cx, double cy, double r, double f, string topC, string lowC, string dark, double lw,
                          Sprite sprite, string bandC, string markC, string style, string shineC)
        {
            double th = f * LID_ANGLE, ph = f * LID_TILT;  // 뚜껑 젖힌 각, 내려다보는 각
            double cth = Math.Cos(th), sth = Math.Sin(th), cph = Math.Cos(ph), sph = Math.Sin(ph);
            Point Proj(double px, double py, double pz) => new(cx + px, cy - (py * cph - pz * sph));
            Point LidPt(double px, double py, double pz)  // 뒤쪽 경첩 (y=0, z=-r) 을 축으로 뚜껑 점을 th 만큼 젖힘
            {
                double u = pz + r, v = py;
                return Proj(px, u * sth + v * cth, u * cth - v * sth - r);
            }

            var ring = Enumerable.Range(0, 36).Select(i => (x: r * Math.Cos(Rad(i * 10)), y: 0.0, z: r * Math.Sin(Rad(i * 10)))).ToList();
            // 뚜껑: 바깥 둥근 면 (뒤로 젖혀져 위쪽에 보임) + 안쪽 면 (보는 쪽으로 향함)
            var dome = Enumerable.Range(0, 19).Select(i => LidPt(r * Math.Cos(Rad(i * 10)), r * Math.Sin(Rad(i * 10)), 0)).ToList();
            dome.AddRange(ring.Select(p => LidPt(p.x, p.y, p.z)));
            dome.Add(LidPt(0, r, 0));
            var hullDome = Hull(dome);
            c.Polygon(hullDome, style == "level" && markC != null ? markC : topC, dark, lw);

            // 뚜껑 바깥 무늬: 닫혔을 때 보이던 그림 좌표(x, y)를 둥근 면 위의 점으로 옮겨 같이 젖힘 (보이지 않는 쪽은 뺌)
            (Point p, bool ok) DomePt(double px, double py)
            {
                double z = Math.Sqrt(Math.Max(0.0, r * r - px * px - py * py));
                double u = z, v = py;  // 면의 바깥쪽 방향도 같이 젖힘
                double ny = u * sth + v * cth, nz = u * cth - v * sth;
                return (LidPt(px, py, z), (ny * sph + nz * cph) / r > 0.06);
            }

            void Mark(IEnumerable<(double x, double y)> pts, string fill, string outline = "", double width = 1)
            {
                var vis = pts.Select(q => DomePt(q.x, q.y)).Where(q => q.ok).Select(q => q.p).ToList();
                if (vis.Count >= 3) c.Polygon(vis, fill, outline, width);
            }

            List<(double x, double y)> ArcPts(double rad, double a0, double a1, int n = 8)
                => Enumerable.Range(0, n + 1).Select(i => (rad * Math.Cos(Rad(a0 + (a1 - a0) * i / n)), rad * Math.Sin(Rad(a0 + (a1 - a0) * i / n)))).ToList();

            double rr = r - lw;
            if ((style == "super" || style == "hyper") && markC != null)  // 슈퍼볼·하이퍼볼의 띠
            {
                var bands = style == "super"
                    ? new[] { (12.0, 44.0, 0.5), (136.0, 168.0, 0.5) }
                    : new[] { (8.0, 46.0, 0.42), (134.0, 172.0, 0.42), (76.0, 104.0, 0.68) };
                foreach (var (a0, a1, inner) in bands)
                    Mark(ArcPts(rr, a0, a1).Concat(ArcPts(rr * inner, a1, a0)), markC);
            }
            else if (style == "safari" && markC != null && f < 0.6)  // 사파리볼의 위장 무늬 (많이 젖혀지면 안 그림)
            {
                foreach (var (col, blob) in SafariBlobs(0.8))
                {
                    var pts = blob.Select(q => DomePt(q.X * r, q.Y * r)).ToList();
                    if (pts.All(q => q.ok))  // 반쯤 넘어간 얼룩은 뚜껑 밖으로 삐져나와 보여서 통째로 뺌
                        c.Polygon(pts.Select(q => q.p).ToList(), SafariColor(col, markC, shineC), "", 1, true);
                }
                c.Polygon(hullDome, "", dark, lw);  // 가장자리에 걸친 얼룩 위로 테두리를 다시 그림
            }
            else if (style == "friend" && markC != null && f < 0.6)  // 프렌드볼 무늬
            {
                foreach (var (_, spot) in FriendSpots())
                {
                    if (spot.Any(q => Math.Sqrt(q.X * q.X + q.Y * q.Y) > 0.86)) continue;  // 가장자리 가까운 무늬는 젖혀진 뚜껑 밖으로 삐져나옴
                    var pts = spot.Select(q => DomePt(q.X * r, q.Y * r)).ToList();
                    if (pts.All(q => q.ok)) c.Polygon(pts.Select(q => q.p).ToList(), markC);
                }
                c.Polygon(hullDome, "", dark, lw);
            }
            else if (style == "level" && markC != null)  // 레벨볼: 노란 뚜껑 위쪽의 검은 부분과 빨간 V
            {
                Mark(LevelBand(rr / r * 0.97, true).Select(q => (q.X * r, q.Y * r)), topC);
                // 젖혀지면 V 끝이 뚜껑 윤곽 밖으로 삐져나와서, 아래 꼭짓점 쪽으로 조금 줄여서 그림
                var (vx, vy) = LEVEL_CHECK[1];
                var chk = LEVEL_CHECK.Select(q => DomePt((vx + (q.x - vx) * 0.6) * r, (vy + (q.y - vy) * 0.6) * r)).ToList();
                if (chk.All(q => q.ok))
                    c.Line(chk.Select(q => q.p).ToList(), shineC ?? "#e0352b", Math.Max(2, Math.Round(LEVEL_CHECK_W * r * 0.6)), false, "round", "miter");
                c.Polygon(hullDome, "", dark, lw);
            }
            else if (style == "master" && markC != null)  // 마스터볼: 분홍 동그라미 둘과 M
            {
                foreach (var sx in new[] { -1, 1 })
                    Mark(Enumerable.Range(0, 12).Select(i => (sx * 0.62 * r + 0.2 * r * Math.Cos(Rad(i * 30)), 0.3 * r + 0.2 * r * Math.Sin(Rad(i * 30)))),
                        markC, dark, 1);
                var m = new[] { (-0.2, 0.34), (-0.2, 0.74), (0.0, 0.5), (0.2, 0.74), (0.2, 0.34) }.Select(q => DomePt(q.Item1 * r, q.Item2 * r)).ToList();
                if (m.All(q => q.ok))
                    c.Line(m.Select(q => q.p).ToList(), markC, Math.Max(2, Math.Round(2.6 * S)), false, "round", "miter");
            }
            if (Math.Sin(th - ph) > 0.05)  // 안쪽 면이 보이는 만큼 (젖힌 각이 내려다보는 각보다 클 때)
            {
                c.Polygon(ring.Select(p => LidPt(p.x, p.y, p.z)).ToList(), "#ece4c6", dark, lw);
                c.Polygon(ring.Select(p => LidPt(p.x * 0.72, 0, p.z * 0.72)).ToList(), "#f6f0da");
            }
            // 아랫부분(그릇): 아래 반구 + 입구 타원, 입구 안쪽은 빛이 새어 나옴
            var bowl = Enumerable.Range(0, 19).Select(i => Proj(r * Math.Cos(Rad(i * 10)), -r * Math.Sin(Rad(i * 10)), 0)).ToList();
            bowl.AddRange(ring.Select(p => Proj(p.x, p.y, p.z)));
            c.Polygon(Hull(bowl), lowC, dark, lw);
            c.Polygon(ring.Select(p => Proj(p.x, p.y, p.z)).ToList(), "#fff0b0", dark, lw);
            c.Polygon(ring.Select(p => Proj(p.x * 0.7, 0, p.z * 0.7)).ToList(), "#fffbe0");
            if (bandC != null)  // 프리미어볼: 입구 둘레의 빨간 띠
            {
                c.Polygon(ring.Select(p => Proj(p.x, p.y, p.z)).ToList(), "", bandC, Math.Max(2, lw));
                if (Math.Sin(th - ph) > 0.05)
                    c.Polygon(ring.Select(p => LidPt(p.x, p.y, p.z)).ToList(), "", bandC, Math.Max(2, lw));
            }
            var hinge = Proj(0, 0, -r);  // 경첩: 뒤쪽 가장자리에 마디 두 개
            double hw = r * 0.2, hh = Math.Max(2.0, r * 0.07);
            foreach (var sx in new[] { -1, 1 })
                c.Rect(hinge.X + sx * r * 0.18 - hw / 2, hinge.Y - hh, hinge.X + sx * r * 0.18 + hw / 2, hinge.Y + hh,
                    "#8d8d8d", dark, Math.Max(1, (int)lw / 2));
            if (sprite != null)  // 볼 속으로 들어가거나 나오는 나몰빼미: 뚜껑·입구 앞, 그릇 앞쪽 테두리 뒤
            {
                double sx = sprite.X, sy = sprite.Y, sw = sprite.W, sh = sprite.H;
                c.Polygon(new[] { cx, cy, sx - sw * 0.4, sy - sh * 0.45, sx + sw * 0.4, sy + sh * 0.45 }, "#ff5a4d", "", 1, false, 0.3);
                c.Image(sprite.Img, sx, sy, true);
                foreach (var (grow, color) in new[] { (0.55, "#ff3b30"), (0.7, "#ff9a8f") })
                    c.Oval(sx - sw * grow, sy - sh * grow, sx + sw * grow, sy + sh * grow, "", color, Math.Max(2, Math.Round(3 * S)));
                var front = Enumerable.Range(0, 19).Select(i => Proj(r * Math.Cos(Rad(i * 10)), -r * Math.Sin(Rad(i * 10)), 0)).ToList();
                front.AddRange(Enumerable.Range(0, 19).Select(i => Proj(r * Math.Cos(Rad(180 - i * 10)), 0, r * Math.Sin(Rad(180 - i * 10)))));
                c.Polygon(front, lowC, dark, lw);
            }
        }

        /// 나몰빼미가 볼 안에 있어야 하는지: 재우기 중이거나, 종료 예고 중이거나, 종료 명령을 보낸 직후
        bool BallWanted() => pomoPhase == "focus" || shutdownAt != null || T.Now() < ballHoldUntil;

        /// 나몰빼미를 볼로 보낼지·꺼낼지 정하고, 둥지에 앉았는지에 맞춰 볼 모양·앞뒤 순서를 갱신
        void UpdateBall(double now)
        {
            bool wanted = BallWanted();
            string st = state;
            if (!hasBall)  // 볼이 없는 캐릭터: 재우기·종료 예고 중에는 제자리에서 자고 (focus), 끝나면 깸
            {
                if (ballShown)
                {
                    ballWin.Hide();
                    ballShown = false;
                }
                sinkNow = 0;
                if (inBall)  // 볼 안에 있던 채로 바뀌었으면 (캐릭터 바꾸기 등) 그 자리에 다시 보이게
                {
                    ShowPet();
                    SetTravelRoom(false);
                    sinkNow = 0;
                    SetState("idle", 1);
                }
                else if (wanted && st is "idle" or "walk" or "sleep" or "home" or "land" or "happy" or "eat" or "goto" or "pet")
                {
                    visit = null;
                    SetState("focus");
                }
                else if (!wanted && st is "focus" or "toball" or "capture" or "release")
                {
                    SetState("idle", 1);
                }
                return;
            }
            if (!ballShown && !hidden)  // 볼이 없는 캐릭터에서 볼이 있는 캐릭터로 바꿨으면 다시 보이게
            {
                ballWin.ShowNA();
                PlaceBall();
                ballShown = true;
                ballSig = null;
            }
            if (st != "capture" && st != "release" && (travelRoom || ballFront))
            {
                SetBallFront(false);
                SetTravelRoom(false);
            }
            if (wanted && !inBall)
            {
                if (st is "idle" or "walk" or "sleep" or "home" or "land" or "happy" or "eat" or "goto" or "pet")
                {
                    visit = null;  // 놀러 간 곳이 있었어도 취소 (볼이 집이라서)
                    SetState("toball");  // 날고 있거나 집어 든 중이면 내려앉은 뒤에
                }
            }
            else if (!wanted)
            {
                if (st == "toball") SetState("idle", 1);
                else if (inBall && st == "focus") StartRelease(now);
                else if (inBall && st != "capture" && st != "release") StartRelease(now);  // 볼 안인데 다른 상태가 됐으면 꺼냄
            }
            // 바닥의 볼 자리에 있으면 볼 위에 서 있음 (창 높이: 볼 위는 PERCH_LIFT 만큼 위, 바닥은 0. 오르내릴 땐 부드럽게)
            bool atBall = !inBall && OnHomeFloor() && AT_BALL_STATES.Contains(state) && Math.Abs(x + W / 2.0 - ballCx) <= 9 * S;
            int tgt = atBall ? -(int)(PERCH_LIFT * S) : 0;
            if (AT_BALL_STATES.Contains(state) || state is "walk" or "home" or "goto" or "eat")
            {
                double dt = Math.Min(0.1, Math.Max(0.0, now - sinkT));
                int stepv = Math.Max(1, (int)(PERCH_LIFT * S * dt / PERCH_SEC));
                sinkNow += Math.Max(-stepv, Math.Min(stepv, tgt - sinkNow));
            }
            else
            {
                sinkNow = tgt;  // 집어 들거나 날 때 등은 바로
            }
            sinkT = now;
            double tilt = 0, lid = 0;
            bool glow = false;
            double burst = -1;
            var fx = ballFx;
            if (fx != null)
            {
                double t = now - fx.T0;
                switch (fx.Kind)
                {
                    case "open":
                        lid = Math.Min(1.0, t / 0.25) * LID_OPEN * S;
                        glow = true;
                        break;
                    case "close":  // 열려 있던 볼이 딸깍 닫힘
                        if (t >= CLOSE_SEC) ballFx = null;
                        else lid = Math.Pow(1 - t / CLOSE_SEC, 2) * LID_OPEN * S;
                        break;
                    case "shake":
                        if (t < CLOSE_SEC) lid = Math.Pow(1 - t / CLOSE_SEC, 2) * LID_OPEN * S;  // 나몰빼미가 들어간 직후엔 먼저 닫힘
                        else if (t >= SHAKE_SEC) ballFx = null;
                        else if ((int)(t / 0.5) < 3)  // 세 번 흔들
                            tilt = ((int)(t / 0.5) % 2 == 0 ? 22 : -22) * Math.Sin(Math.PI * (t % 0.5) / 0.5);
                        else glow = true;  // 딸깍 하고 빨간 불이 켜짐
                        break;
                    case "burst":
                        lid = Math.Min(1.0, t / 0.15) * LID_OPEN * S;
                        glow = true;
                        burst = t;
                        break;
                    case "flash":  // 볼 단계가 오를 때 (뚜껑은 그대로, 빛줄기만)
                        if (t >= 0.8) ballFx = null;
                        else burst = t;
                        break;
                }
            }
            bool inside = inBall && ballFx == null;
            if (inside) glow = (int)(now * 1.6) % 2 == 0;  // 자는 동안 버튼이 천천히 깜빡
            int zstep = inside ? (frame / 15) % 3 : -1;
            var sprite = TravelSprite();
            string sig = $"{BallTier()}|{Math.Round(tilt)}|{Math.Round(lid)}|{glow}|{(burst >= 0 ? Math.Round(burst * 20) : -1)}|{zstep}|"
                         + (sprite == null ? "-" : $"{sprite.Idx},{Math.Round(sprite.X)},{Math.Round(sprite.Y)}");
            if (sig != ballSig)
            {
                ballSig = sig;
                DrawBall(tilt, lid, glow, burst, zstep, sprite: sprite);
            }
        }

        /// 주 모니터 바닥에 서 있는지 (몬스터볼이 있는 바닥)
        bool OnHomeFloor() => surface == IntPtr.Zero && Math.Abs(y - Ground()) < 3 && MonitorAt(x + W / 2.0) == homeArea;

        /// 볼(둥지)로 감: 둥지에 앉아 있으면 빨려 들어가고, 같은 바닥이면 걸어서, 그 밖에는 날아서
        void StepToball(double now)
        {
            double d = ballCx - (x + W / 2.0);
            if (OnHomeFloor() && Math.Abs(d) <= 9 * S)
            {
                capT0 = now;
                ballFx = new Fx { Kind = "open", T0 = now };
                SetTravelRoom(true);
                SetState("capture");
            }
            else if (OnHomeFloor() && Math.Abs(d) <= 320 * S)
            {
                dir = d > 0 ? 1 : -1;
                x += dir * Math.Min(2.0 * S * k, Math.Abs(d));
            }
            else
            {
                FlyTo(ballCx, ballFloor);
            }
        }

        /// 볼로 들어가고 나오는 동안만 나몰빼미 창을 아래로 늘려서, 볼 한가운데까지 가도 창 끝에서 잘리지 않게
        void SetTravelRoom(bool on)
        {
            if (on == travelRoom) return;
            travelRoom = on;
            int hh = H + (on ? (int)(BALL_D * S * 0.6) : 0);
            canvas.SetSizePx(W, hh);
            root.SizePx(W, hh);
        }

        /// 볼 속으로 들어가는 뒤쪽 절반은 볼이 나몰빼미 앞 (볼 테두리 안으로 쏙 들어가는 것처럼 보이게)
        void SetBallFront(bool front)
        {
            if (front != ballFront)
            {
                ballFront = front;
                Restack();
            }
        }

        void FinishCapture(double now)
        {
            SetBallFront(false);
            SetTravelRoom(false);
            inBall = true;
            root.Hide();
            SetState("focus");
            ballFx = new Fx { Kind = "shake", T0 = now };
        }

        void StartRelease(double now)
        {
            relT0 = now;
            ballFx = new Fx { Kind = "burst", T0 = now };
            SetState("release");
        }

        /// 볼에서 나온 나몰빼미 창을 둥지 자리에 다시 보이게 함
        void ShowPet()
        {
            x = ballCx - W / 2.0;
            surface = leftSurface = IntPtr.Zero;
            dir = -1;
            PickMonitor();
            y = Ground();
            inBall = false;
            sinkNow = -(int)(PERCH_LIFT * S);
            ballSig = null;
            SetTravelRoom(true);
            root.MovePx((int)x, (int)y + sinkNow);
            root.ShowNA();
            root.MovePx((int)x, (int)y + sinkNow);
            lastPos = null;
            lastSig = null;
            Restack();
        }

        /// 볼을 눌렀을 때 (나몰빼미는 볼 위에 따로 서 있어서 나몰빼미를 누르면 나몰빼미 창이 받음)
        void BallPress() => ballRoute = "ball";

        void BallMotion()
        {
            if (ballRoute == "pet") OnMotion();
        }

        void BallRelease()
        {
            string route = ballRoute;
            ballRoute = null;
            if (route == "pet") OnRelease();
            else if (route == "ball") BallClick();
        }

        /// 빈 볼을 누르면 재우기 시작. 자는 중이면 남은 시간을 알려 주고, 한 번 더 누르면 깨움
        void BallClick()
        {
            double now = T.Now();
            if (state is "toball" or "capture" or "release") return;
            if (inBall)
            {
                if (pomoPhase == "focus")
                {
                    if (now < ballClickUntil)
                    {
                        ballClickUntil = 0;
                        PomoStop();
                    }
                    else
                    {
                        int left = Math.Max(0, (int)(pomoEnd - now));
                        ballClickUntil = now + 6;
                        Say($"쿨쿨... {Math.Max(1, (int)Math.Ceiling(left / 60.0))}분 뒤에 일어날게요.\n(한 번 더 누르면 깨워요)", 6);
                    }
                }
                return;
            }
            if (pomoPhase != "focus") PomoStart();
        }

        record TravelPose(double Q, int Idx, Img Img, double Cx, double Cy, double Sw, double Sh, double Bx, double By);

        /// 볼로 들어가거나 나오는 나몰빼미의 지금 모습 (나몰빼미 창 안 좌표)
        TravelPose GetTravelPose()
        {
            double q = state == "capture" ? travel : 1.0 - travel;  // 0=서 있던 자리, 1=볼 속
            bool flip = dir > 0;
            var steps = imgTravel[flip];
            int idx = Math.Min(steps.Count - 1, (int)(q * steps.Count));
            var (z, kk) = TRAVEL_SCALES[idx];
            double sc = (double)z / kk;
            double c0x = W / 2.0, c0y = mt + ih / 2.0;  // 서 있을 때 그림 한가운데
            double bx = ballCx - x;
            double by = ballCy - y - sinkNow;  // 볼 입구 한가운데
            double ty = by + 0.55 * ballR;     // 끝에는 그릇 속으로 가라앉음
            double e = q * q * (3 - 2 * q);
            double cx = c0x + (bx - c0x) * e;
            double cy = c0y + (ty - c0y) * e - Math.Sin(Math.PI * q) * 10 * S;
            return new TravelPose(q, idx, steps[idx], cx, cy, iw * sc, ih * sc, bx, by);
        }

        /// 볼 속으로 들어가는 뒤쪽 절반(q>=0.5)은 볼 그림 안에서 그림 (볼 좌표). 아니면 null
        Sprite TravelSprite()
        {
            if (state != "capture" && state != "release" || inBall) return null;
            var p = GetTravelPose();
            if (p.Q < 0.5) return null;
            double ox = x - (int)(ballCx - ballSize.w / 2.0);
            double oy = (int)y + winBob + sinkNow - (int)(ballFloor - ballZroom - (int)(BALL_D * S));
            return new Sprite(p.Img, p.Cx + ox, p.Cy + oy, p.Sw, p.Sh, p.Idx);
        }

        /// 볼 속으로 빨려 들어가거나 튀어나오는 모습: 작아지며 볼 한가운데로 모이고 빨간 빛을 띰
        /// (앞쪽 절반만 여기서 그리고, 볼 입구로 들어가는 뒤쪽 절반은 DrawOpenBall 이 그림)
        void DrawTravel()
        {
            var c = canvas;
            var p = GetTravelPose();
            if (p.Q >= 0.5) return;
            c.Polygon(new[] { p.Bx, p.By, p.Cx - p.Sw * 0.4, p.Cy - p.Sh * 0.45, p.Cx + p.Sw * 0.4, p.Cy + p.Sh * 0.45 },
                "#ff5a4d", "", 1, false, 0.3);  // 볼에서 뻗는 빛줄기 (반투명)
            c.Image(p.Img, p.Cx, p.Cy, true);
            foreach (var (grow, color) in new[] { (0.55, "#ff3b30"), (0.7, "#ff9a8f") })
                c.Oval(p.Cx - p.Sw * grow, p.Cy - p.Sh * grow, p.Cx + p.Sw * grow, p.Cy + p.Sh * grow, "", color, Math.Max(2, Math.Round(3 * S)));
        }

        /// 밥그릇 (안쪽은 진하게, 앞에 나뭇잎 무늬). 그림 좌표는 그릇 가운데가 x=0, 바닥면이 y=0
        void DrawBowl()
        {
            var c = bowlCanvas;
            double s = bowlS;
            c.Clear();
            double lw = Math.Max(1, Math.Round(2 * s));
            double Rb = BOWL_R;
            double[] P(params double[] pts) => pts.Select((v, i) => i % 2 == 0 ? (v + Rb + 4) * s : (v + 30) * s).ToArray();
            string dark = "#4e3218", bowl = "#e9845e", bowlD = "#8a3f24", bowlIn = "#7a3a24";
            var a = P(-Rb, -42, Rb, 2);
            c.Arc(a[0], a[1], a[2], a[3], 180, 180, "chord", bowl, dark, lw);  // 그릇 몸통 (아래 반원)
            var o1 = P(-Rb - 2, -25, Rb + 2, -16);
            c.Oval(o1[0], o1[1], o1[2], o1[3], "#f3a07f", dark, lw);  // 테두리
            var o2 = P(-Rb + 4, -24, Rb - 4, -18);
            c.Oval(o2[0], o2[1], o2[2], o2[3], bowlIn);  // 안쪽
            c.Line(P(-Rb + 7, -9, -6, -3), "#ffd2bf", lw, true);  // 반짝임
            var o3 = P(4, -11, 16, -4);
            c.Oval(o3[0], o3[1], o3[2], o3[3], "#58b84f", bowlD, 1);  // 나뭇잎 무늬
        }

        /// 발판의 영역. 보이는 앱 창이면 그 영역, 아니면 null (바닥은 발판이 아님)
        Area? SurfRect(IntPtr surf)
        {
            if (surf == IntPtr.Zero || !perchVar.Get()) return null;
            var rect = Win32.WinRect(surf);
            if (rect != null && Win32.IsZoomedWindow(surf)) return null;
            return rect;
        }
    }
}

// 집·놀러 가기·열린 창 위에 서기 (Python 판 pet/roaming.py)
using System;
using System.Linq;

namespace MySecretary
{
    public partial class Pet
    {
        // ---------- 집 / 놀러 간 곳 ----------
        /// 지금 머무를 곳 (발판, 기준 x). 잠깐 놀러 간 곳이 있으면 그곳, 아니면 바닥의 몬스터볼 (발판 없음 = 바닥)
        (IntPtr surf, double dx) Anchor()
        {
            var v = visit;
            if (v != null && T.Now() < v.Until && (v.Surface == IntPtr.Zero || SurfRect(v.Surface) != null))
                return (v.Surface, v.Dx);
            visit = null;
            return (IntPtr.Zero, ballCx);
        }

        IntPtr HomeSurface => Anchor().surf;

        /// 머무를 곳 중심의 화면 x
        double HomeCx()
        {
            var (surf, dx) = Anchor();
            if (surf == IntPtr.Zero) return dx;
            var r = SurfRect(surf);
            return r != null ? r.Value.L + dx : dx;
        }

        double HomeY()
        {
            var rect = SurfRect(HomeSurface);
            return rect != null ? rect.Value.T : FloorAt(HomeCx());  // 바닥이면 그 자리 모니터의 바닥
        }

        double HomeRange()
        {
            Anchor();  // 놀러 간 곳이 끝났으면 정리
            return (visit != null ? Cfg.HOME_RANGE : 6) * S;  // 볼 집은 둥지라서 거의 안 움직임
        }

        /// 지금 있는 곳 주변에 잠시 머물기 (볼 근처면 그냥 집)
        void StartVisit((double, double) secsRange)
        {
            double cx = x + W / 2.0;
            if (surface == IntPtr.Zero && MonitorAt(cx) == homeArea && Math.Abs(cx - ballCx) < 140 * S)
            {
                visit = null;
                return;
            }
            var rect = SurfRect(surface);
            visit = new Visit
            {
                Surface = rect != null ? surface : IntPtr.Zero,
                Dx = rect != null ? cx - rect.Value.L : cx,
                Until = T.Now() + R.U(secsRange),
            };
        }

        bool AtHome() => surface == HomeSurface && Math.Abs(x + W / 2.0 - HomeCx()) <= HomeRange() + 2;

        void GoHome()
        {
            if (HomeSurface == IntPtr.Zero && surface != IntPtr.Zero)
            {
                // 집은 바닥인데 창 위에 있으면 파닥이며 집으로 날아 내려감
                leftSurface = surface;
                FallDown();
            }
            else if (HomeSurface != IntPtr.Zero && surface != HomeSurface)
                StartFly();  // 집인 창으로 날아감
            else if (FarFromHome())
                StartFly();  // 멀리 있으면 걸어가지 않고 바로 날아서 돌아감
            else
                SetState("home");
        }

        /// 집이 다른 모니터에 있거나 걸어가기엔 먼지 (이럴 땐 걷지 않고 날아서 돌아감)
        bool FarFromHome()
        {
            double cx = x + W / 2.0, hx = HomeCx();
            return Math.Abs(hx - cx) > 400 * S || MonitorAt(cx) != MonitorAt(hx);
        }

        void ChooseNext()
        {
            if (BallWanted())  // 재우기 중 등: 볼 안에 있거나 볼로 가는 중
            {
                SetState(inBall ? "focus" : "toball");
                return;
            }
            if (!roamVar.Get())
            {
                if (!AtHome())
                {
                    GoHome();
                    return;
                }
                if (OnHomeFloor() && monitors.Count > 1 && wanderVar.Get() && R.Next() < Cfg.WANDER_CHANCE)
                    VisitOtherMonitor();  // 가끔 다른 모니터로 놀러 감
                else  // 둥지(볼)에서는 걸어 다니지 않고 가만히. 혼자서 잠들지는 않음 (재우기를 눌렀을 때만 잠)
                    SetState("idle", R.U(3, 7));
                return;
            }
            double r = R.Next();
            if (r < 0.50)
            {
                if (R.Next() < 0.4) dir = -dir;
                SetState("walk", R.U(3, 8));
            }
            else if (r < 0.85)
                SetState("idle", R.U(2, 5));
            else
                StartFly();
        }

        /// 다른 모니터 바닥으로 날아가서 VISIT_OTHER 초 동안 그 근처에서 놀다가 볼로 돌아옴
        void VisitOtherMonitor(bool announce = false)
        {
            var here = MonitorAt(x + W / 2.0);
            var others = monitors.Where(m => m != here).ToList();
            if (others.Count == 0)
            {
                if (announce) Say("모니터가 하나뿐이에요.", 3);
                return;
            }
            var m = R.Choice(others);
            double cx = m.L + (m.R - m.L) * R.U(0.25, 0.75);
            visit = new Visit { Surface = IntPtr.Zero, Dx = cx, Until = T.Now() + R.U(Cfg.VISIT_OTHER) };
            if (announce) Say("저쪽 모니터 구경 갈래요!", 2);
            StartFly();
        }

        /// 메뉴 '집으로 돌아가기': 어디에 있든 날아서 바닥의 몬스터볼 집으로 돌아가 내려앉음
        void FlyHome()
        {
            if (state is "drag" or "flutter") return;  // 집어 든 중이거나 이미 날아서 집으로 가는 중
            visit = null;  // 놀러 간 곳이 있으면 취소. 안 그러면 놀러 간 곳을 '집'으로 봄
            if (AtHome() && !(state is "fall" or "hover" or "fly" or "glide"))
            {
                Say("이미 집에 있어요!", 2);
                return;
            }
            Say("집으로 갈래요!", 2);
            FlyTo(HomeCx(), HomeY());
        }

        /// 가운데 x, 발이 닿을 높이 y 로 날아가서 내려앉음 (어디에 있든)
        void FlyTo(double tx, double ty)
        {
            surface = leftSurface = IntPtr.Zero;
            thrown = false;
            RefreshPlatforms();
            dir = tx > x + W / 2.0 ? 1 : -1;
            flyPlat = (tx, ty);
            flyTarget = Math.Max(top + 10 * S, Math.Min(y, ty - foot) - R.U(80, 160) * S);
            SetState("fly");
        }

        void StartFly()
        {
            if (state is "drag" or "fall" or "flutter" or "hover" or "fly" or "glide") return;
            surface = IntPtr.Zero;
            dir = R.Sign();
            flyPlat = null;
            RefreshPlatforms();  // 날아가 앉을 창을 고르려고 지금 창 목록을 읽음
            var roomy = platforms.Where(p => p.R - p.L >= 100 * S).ToList();
            if (!roamVar.Get())
            {
                // 집 모드: 살짝 날아올랐다가 집으로 돌아와 내려앉기
                double hy = HomeY();
                flyPlat = (HomeCx(), hy);
                flyTarget = Math.Max(top + 10 * S, Math.Min(y, hy - foot) - R.U(80, 160) * S);
            }
            else if (roomy.Count > 0 && R.Next() < 0.6)
            {
                // 열린 창 중 하나를 골라 그 위로 날아가 내려앉기
                var p = R.Choice(roomy);
                flyPlat = ((p.L + p.R) / 2, p.Y);
                flyTarget = Math.Max(top + 10 * S, p.Y - foot - 60 * S);
            }
            else
            {
                flyTarget = Math.Max(top + 20 * S, y - R.U(150, 350) * S);
            }
            SetState("fly");
        }

        // ---------- 창 위에 서기 ----------
        void RefreshPlatforms()
        {
            lastPlatforms = T.Now();
            platforms = new();
            if (!perchVar.Get()) return;
            try
            {
                platforms.AddRange(Win32.FindPlatforms(new Area((int)Left, (int)vtop, (int)Right, (int)vbottom)));  // 모든 모니터
            }
            catch (Exception) { }
        }

        /// 이번 틱에 발이 지나간 창 윗변 중 가장 위의 것
        Platform? Landing(double prevFeet)
        {
            double cx = x + W / 2.0, feet = y + foot;
            Platform? best = null;
            foreach (var p in platforms)
            {
                if (p.Hwnd == leftSurface) continue;  // 방금 일부러 뛰어내린 창
                // 집 모드에서는 사용자가 던졌을 때, 머무를 창으로 돌아갈 때만 창 위에 내려앉음
                if (!(roamVar.Get() || thrown || p.Hwnd == HomeSurface)) continue;
                if (p.L <= cx && cx <= p.R && prevFeet <= p.Y + 1 && feet >= p.Y && (best == null || p.Y < best.Value.Y))
                    best = p;
            }
            return best;
        }

        void StandOn(IntPtr hwnd)
        {
            var rect = SurfRect(hwnd);
            surface = rect != null ? hwnd : IntPtr.Zero;
            surfLeft = rect?.L ?? 0;
            leapOk = false;
            leftSurface = IntPtr.Zero;
        }

        void Drop()
        {
            leftSurface = surface;
            surface = IntPtr.Zero;
            vx = dir * 1.5 * S;
            vy = -3 * S;
            SetState("fall");
        }

        /// 발밑이 사라졌을 때: 집 모드면 날개를 파닥이며 집으로 날아가고, 자유 모드면 그냥 떨어짐
        void FallDown()
        {
            if (surface != IntPtr.Zero) leftSurface = surface;  // 방금 있던 발판에 바로 다시 내려앉지 않게
            surface = IntPtr.Zero;
            vx = vy = 0;
            SetState(roamVar.Get() ? "fall" : "flutter");
        }

        /// 발밑(바닥 또는 창)을 따라 위치를 맞춤. 발밑이 사라지면 떨어지기 시작하고 false
        bool FollowSurface(double ground)
        {
            if (surface == IntPtr.Zero)
            {
                if (y < ground - 1)
                {
                    FallDown();
                    return false;
                }
                y = ground;
                return true;
            }
            var rect = SurfRect(surface);
            if (rect != null)
            {
                var r = rect.Value;
                x += r.L - surfLeft;  // 창을 옮기면 같이 이동
                surfLeft = r.L;
                double cx = x + W / 2.0;
                if (r.L <= cx && cx <= r.R && top + 60 <= r.T && r.T <= bottom - 20)
                {
                    y = r.T - foot;
                    return true;
                }
            }
            FallDown();
            return false;
        }

        /// 창 위를 걷다가 끝에 오면 대부분 돌아서고, 가끔은 그냥 뛰어내림
        void AvoidWindowEdge(double stp)
        {
            if (surface == IntPtr.Zero || leapOk) return;
            var rect = SurfRect(surface);
            if (rect == null) return;
            double ncx = x + W / 2.0 + dir * stp;
            double margin = 15 * S;
            if (!(rect.Value.L + margin <= ncx && ncx <= rect.Value.R - margin))
            {
                if (roamVar.Get() && R.Next() < 0.25) leapOk = true;
                else dir = -dir;
            }
        }

        void TurnAtEdges()
        {
            if (x < Left)
            {
                x = Left;
                dir = 1;
            }
            else if (x > Right - W)
            {
                x = Right - W;
                dir = -1;
            }
        }
    }
}

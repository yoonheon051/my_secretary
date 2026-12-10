// 매 틱마다 움직임·물리 갱신 (Python 판 pet/main_loop.py)
using System;
using System.Linq;

namespace MySecretary
{
    public partial class Pet
    {
        static readonly string[] AIRBORNE = { "fall", "hover", "flutter", "fly", "glide" };

        /// 이번 틱에 프레임 번호가 n 의 배수를 지났는지 (틱마다 프레임이 여러 개 넘어갈 수 있어서)
        bool Crossed(int n) => frame / n != (frame - step) / n;

        /// 가만히 서 있거나 자는 중이라 화면을 자주 그릴 필요가 없는지
        bool Calm()
            => state is "idle" or "sleep" or "focus" && Items.Count == 0 && !dragging
               && surface == IntPtr.Zero && statusWin == null
               && T.Now() >= heartUntil && ballFx == null
               && !AnimatedPose();  // 움직이는 그림(여러 장)을 보여 줄 땐 장을 넘겨야 함

        /// Ctrl+Alt+H: 회의·발표 중에 나몰빼미를 화면에서 잠깐 치웠다가 다시 나오게 함
        void ToggleHidden()
        {
            hidden = !hidden;
            if (hidden)
            {
                HideBubble();
                CloseStatus();
                HideBowl();
                root.Hide();
                ballWin.Hide();
                foreach (var it in Items) it.Win.Hide();
            }
            else
            {
                root.ShowNA();
                if (hasBall)  // 볼이 없는 캐릭터는 볼을 다시 띄우지 않음
                {
                    ballWin.ShowNA();
                    PlaceBall();
                }
                foreach (var it in Items) it.Win.ShowNA();
                lastPos = null;
                ballSig = null;
                lastFrameT = T.Now();
                if (inBall) root.Hide();
                Restack();
            }
        }

        void Tick()
        {
            int wait = Cfg.TICK_MS;
            try
            {
                if (hidden)  // 숨어 있는 동안은 단축키만 확인
                {
                    UpdateHotkeys();
                    wait = 200;
                    return;
                }
                TickBody();
                if (Calm()) wait = Cfg.CALM_TICK_MS;
                else if (state is "walk" or "home" && !dragging) wait = Cfg.WALK_TICK_MS;
            }
            finally
            {
                After(wait, Tick);  // 중간에 오류가 나도 다음 틱은 돎 (오류는 error.log 에)
            }
        }

        void TickBody()
        {
            double now = T.Now();
            // 지난 틱 이후 흐른 시간만큼 프레임을 넘김 (느린 틱에서도 애니메이션·걷는 속도는 같게)
            double kk = (now - lastFrameT) * 1000 / Cfg.TICK_MS;
            k = Math.Max(1.0, Math.Min(5.0, kk));                     // 걷는 거리 배율
            step = Math.Max(1, Math.Min(10, (int)Math.Round(kk, MidpointRounding.ToEven)));  // 넘길 프레임 수
            lastFrameT = now;
            frame += step;
            if (now - lastAreaCheck >= 2)
            {
                lastAreaCheck = now;
                var before = homeArea;
                UpdateArea();
                if (homeArea != before) PlaceHome();  // 작업 표시줄·해상도·주 모니터가 바뀌면 볼도 옮김
            }
            if (now - lastRestack >= 3)  // 다른 '항상 위' 창에 가려지지 않게 가끔 앞뒤 순서를 다시 맞춤
            {
                lastRestack = now;
                Restack();
            }
            CheckTimers(now);
            UpdatePet(now);
            UpdateMail();
            UpdateBrief();
            UpdateHolidays(now);
            UpdateGcal(now);
            UpdateWeather(now);
            UpdateCheer(now);
            UpdateClaude(now);
            UpdateShutdown(now);
            CheckMorning(now);
            UpdateHotkeys();
            UpdateSlack();

            PickMonitor();  // 지금 있는 모니터의 바닥·위쪽 (모니터마다 높이가 다를 수 있음)
            UpdateBall(now);
            UpdateBowl(now);
            string st = state;
            double ground = Ground();
            // 다른 창 목록은 내려앉을 곳을 찾을 때(공중에 있을 때)만 필요함
            if (AIRBORNE.Contains(st) && now - lastPlatforms >= 0.5)
                RefreshPlatforms();
            if (st == "drag")
            {
                surface = leftSurface = IntPtr.Zero;
            }
            else if (st == "fall")
            {
                double prev = y + foot;
                vy += 0.9 * S;
                vx *= 0.99;
                x += vx;
                y += vy;
                if (x < Left || x > Right - W)
                {
                    x = Math.Min(Math.Max(x, Left), Right - W);
                    vx = -vx * 0.5;
                }
                if (y < top)
                {
                    y = top;
                    vy = 0;
                }
                var plat = Landing(prev);
                if (plat != null || y >= ground)
                {
                    if (plat != null)
                    {
                        y = plat.Value.Y - foot;
                        StandOn(plat.Value.Hwnd);
                    }
                    else
                    {
                        y = ground;
                        surface = leftSurface = IntPtr.Zero;
                    }
                    dizzy = thrown && vy > 22 * S;
                    if (thrown)  // 옮겨 놓은 곳 주변에서 잠시 놀다가 볼로 돌아감
                        StartVisit(Cfg.VISIT_MOVED);
                    thrown = false;
                    vx = vy = 0;
                    SetState("land", dizzy ? 1.5 : 0.3);
                    if (dizzy)
                    {
                        Gain(0, -5);
                        Say("어지러워요...", 1.5);
                    }
                    else if (!greeted)
                    {
                        greeted = true;
                        if (bubbleUntil == 0)  // 브리핑·메일 알림 같은 말풍선을 덮지 않게
                            Say("우클릭하면 상태 카드가 나와요.", 5);
                    }
                }
            }
            else if (st == "hover")
            {
                // 마우스로 옮겨 놓았을 때: 던진 힘은 점점 줄고, 날개를 파닥이며 천천히 내려앉음
                double prev = y + foot;
                vx *= 0.93;
                // 위·아래로 던진 힘이 내려오는 속도로 바뀜. 높이 있으면 빠르게, 땅에 가까울수록 사뿐히
                double fallSpeed = Math.Max(2.5 * S, Math.Min(9 * S, (ground - y) / 70));
                vy += (fallSpeed - vy) * 0.1;
                if (Math.Abs(vx) > 0.8 * S)
                    dir = vx > 0 ? 1 : -1;
                x += vx;
                y += vy + Math.Sin(frame * 0.5) * 0.8 * S;
                if (x < Left || x > Right - W)
                {
                    x = Math.Min(Math.Max(x, Left), Right - W);
                    vx = -vx * 0.5;
                }
                if (y < top)
                {
                    y = top;
                    vy = Math.Max(vy, 0);
                }
                var plat = Landing(prev);
                if (plat != null || y >= ground)
                {
                    if (plat != null)
                    {
                        y = plat.Value.Y - foot;
                        StandOn(plat.Value.Hwnd);
                    }
                    else
                    {
                        y = ground;
                        surface = leftSurface = IntPtr.Zero;
                    }
                    StartVisit(Cfg.VISIT_MOVED);  // 옮겨 놓은 곳 주변에서 잠시 놀다가 볼로
                    thrown = false;
                    vx = vy = 0;
                    SetState("land", 0.3);
                }
            }
            else if (st == "flutter")
            {
                // 날개를 파닥이며 천천히 내려오면서 집 쪽으로 이동.
                // 집까지 남은 가로 거리에 맞춰 내려오는 속도를 조절해서 집 근처에 내려앉음
                double prev = y + foot;
                double cx = x + W / 2.0;
                double d = HomeCx() - cx;
                if (Math.Abs(d) > 2 * S)
                    dir = d > 0 ? 1 : -1;
                double hspeed = Math.Max(4 * S, Math.Min(12 * S, Math.Abs(d) / 60));  // 멀면 빠르게, 가까워질수록 천천히
                x += dir * Math.Min(hspeed, Math.Abs(d));
                double targetY = HomeY() - foot;
                double framesLeft = Math.Max(Math.Abs(d) / hspeed, 1);
                y += Math.Max(1.5 * S, Math.Min(6 * S, (targetY - y) / framesLeft));
                y += Math.Sin(frame * 0.5) * 0.8 * S;  // 파닥일 때 살짝 출렁임
                var plat = Landing(prev);
                if (plat != null || y >= ground)
                {
                    if (plat != null)
                    {
                        y = plat.Value.Y - foot;
                        StandOn(plat.Value.Hwnd);
                    }
                    else
                    {
                        y = ground;
                        surface = leftSurface = IntPtr.Zero;
                    }
                    SetState("land", 0.3);
                    if (!greeted)
                    {
                        greeted = true;
                        if (bubbleUntil == 0)
                            Say("우클릭하면 상태 카드가 나와요.", 5);
                    }
                }
            }
            else if (st == "fly")
            {
                bool far = false;
                if (flyPlat != null)  // 내려앉을 곳 쪽으로
                {
                    double d = flyPlat.Value.x - (x + W / 2.0);
                    dir = d > 0 ? 1 : -1;
                    x += dir * Math.Min(Math.Max(3 * S, Math.Min(10 * S, Math.Abs(d) / 50)), Math.Abs(d));  // 멀면 빠르게
                    far = Math.Abs(d) > 40 * S;
                }
                else
                {
                    x += dir * 1.5 * S;
                }
                if (y > flyTarget) y -= 3 * S;
                TurnAtEdges();
                // 목표 높이에 닿았고 내려앉을 곳 근처면 활공 시작 (멀면 그 높이에서 계속 날아감)
                var it = TargetItem();
                // 바닥의 열매·공이 보이면 바로 활공해서 내려감. 밥그릇 열매면 끝까지 날아감
                if ((y <= flyTarget && !far) || (it != null && !it.InBowl))
                    SetState("glide");
            }
            else if (st == "glide")
            {
                double prev = y + foot;
                var it = TargetItem();
                if (it != null && it.InBowl) it = null;  // 밥그릇 열매면 바닥으로 내리꽂지 말고 가려던 곳에 내려앉기
                if (it != null)  // 먹이나 공이 보이면 그쪽으로 빠르게 내려감
                {
                    double d = (it.X + it.Size / 2.0) - (x + W / 2.0);
                    dir = d > 0 ? 1 : -1;
                    y += 4 * S;
                    x += dir * Math.Min(3 * S, Math.Abs(d));
                }
                else if (flyPlat != null)
                {
                    double d = flyPlat.Value.x - (x + W / 2.0);
                    dir = d > 0 ? 1 : -1;
                    // 내려앉을 곳이 많이 아래면 (바닥이 낮은 모니터 등) 더 빨리 내려감: 약 2초 안에
                    double drop = flyPlat.Value.y - foot - y;
                    y += Math.Max(1.6 * S, Math.Min(8 * S, drop / 60));
                    x += dir * Math.Min(2.6 * S, Math.Abs(d));
                }
                else
                {
                    y += 1.1 * S;
                    x += dir * 2.6 * S;
                }
                TurnAtEdges();
                var plat = it != null ? null : Landing(prev);
                if (plat != null || y >= ground)
                {
                    if (plat != null)
                    {
                        y = plat.Value.Y - foot;
                        StandOn(plat.Value.Hwnd);
                    }
                    else
                    {
                        y = ground;
                        surface = leftSurface = IntPtr.Zero;
                    }
                    flyPlat = null;
                    SetState("idle", R.U(1, 3));
                }
            }
            else if (!FollowSurface(ground))
            {
                // 발밑이 사라져서 떨어지기 시작함
            }
            else
            {
                if (st is "idle" or "walk" or "sleep" or "home" && pomoPhase != "focus" && TargetItem() != null)
                {
                    if (st == "sleep") Say("앗, 뭐가 떨어졌다!", 1.5);
                    st = "goto";
                    SetState("goto");
                }
                else if (!roamVar.Get() && st is "idle" or "walk" or "sleep" && Crossed(15) && !AtHome())
                {
                    // 놀러 간 시간이 끝났으면 하던 걸 멈추고 볼로 돌아감
                    GoHome();
                    st = state;
                }
                if (st == "walk")
                {
                    double stp = (full < 30 ? 1.0 : 1.6) * S * k;
                    if (!roamVar.Get() && surface == HomeSurface)
                    {
                        // 집 범위를 벗어나려 하면 돌아서기
                        double hc = HomeCx(), cx = x + W / 2.0;
                        if (Math.Abs(cx + dir * stp - hc) > HomeRange())
                            dir = hc > cx ? 1 : -1;
                    }
                    AvoidWindowEdge(stp);
                    if (BlockedAhead(stp))  // 바닥이 더 높은 모니터 쪽: 벽처럼 돌아섬
                        dir = -dir;
                    x += dir * stp;
                    TurnAtEdges();
                }
                else if (st == "home")
                {
                    if (surface != HomeSurface)
                    {
                        GoHome();
                    }
                    else
                    {
                        double d = HomeCx() - (x + W / 2.0);
                        if (Math.Abs(d) < HomeRange() * 0.5)
                            SetState("idle", R.U(2, 5));
                        else if (FarFromHome())  // 걸어가기엔 멀거나 다른 모니터: 날아서 감
                            StartFly();
                        else
                        {
                            dir = d > 0 ? 1 : -1;
                            double stp = Math.Min(1.8 * S * k, Math.Abs(d));
                            if (BlockedAhead(stp))  // 걸어서 못 올라가는 모니터 경계: 날아서 감
                                StartFly();
                            else
                            {
                                x += dir * stp;
                                TurnAtEdges();
                            }
                        }
                    }
                }
                else if (st == "goto")
                {
                    var it = TargetItem();
                    if (it == null)
                    {
                        ChooseNext();
                    }
                    else if (it.InBowl)
                    {
                        // 밥그릇 열매: 주 모니터 바닥을 걸어서 밥그릇 왼쪽으로. 다른 곳에 있으면 날아옴
                        double eatX = bowlCx + EAT_DX * S;
                        if (!OnHomeFloor())
                        {
                            visit = null;
                            FlyTo(eatX, ballFloor);
                        }
                        else
                        {
                            double d = eatX - (x + W / 2.0);
                            if (Math.Abs(d) > 1)
                            {
                                dir = d > 0 ? 1 : -1;
                                x += dir * Math.Min(2.2 * S * k, Math.Abs(d));
                            }
                            else if (it.NearGround())
                            {
                                dir = 1;  // 밥그릇이 오른쪽에 있어서 오른쪽을 보고 먹기
                                ReachItem(it);
                            }
                        }
                    }
                    else
                    {
                        double d = (it.X + it.Size / 2.0) - (x + W / 2.0);
                        double speed = 2.4 * S;
                        dir = d > 0 ? 1 : -1;
                        x += dir * Math.Min(speed, Math.Abs(d));
                        x = Math.Min(Math.Max(x, Left), Right - W);
                        bool atWall = x == Left || x == Right - W;
                        bool close = Math.Abs(d) < 10 * S || (atWall && Math.Abs(d) < W / 2.0);
                        if (surface != IntPtr.Zero)
                        {
                            // 창 위에서 바로 아래에 있으면 뛰어내림
                            if (Math.Abs(d) < W / 3.0) Drop();
                        }
                        else if (it.NearGround() && close)
                        {
                            ReachItem(it);
                        }
                    }
                }
                else if (st == "idle" && R.Next() < 0.006 * step)
                {
                    dir = -dir;  // 가끔 반대쪽을 둘러봄
                }
                else if (st == "toball")
                {
                    StepToball(now);
                }
                else if (st == "capture")
                {
                    travel = Math.Min(1.0, (now - capT0) / CAPTURE_SEC);
                    SetBallFront(travel >= 0.5);
                    if (travel >= 1.0) FinishCapture(now);
                }
                else if (st == "release")
                {
                    double p = (now - relT0) / RELEASE_SEC;
                    if (p >= 0.2 && inBall)  // 볼이 열린 뒤에 나몰빼미가 튀어나옴
                        ShowPet();
                    travel = Math.Min(1.0, Math.Max(0.0, (p - 0.2) / 0.8));
                    SetBallFront(travel < 0.5);
                    if (p >= 1.0)
                    {
                        SetBallFront(false);
                        SetTravelRoom(false);
                        ballFx = new Fx { Kind = "close", T0 = now };
                        SetState("happy", 1.3);
                    }
                }
                if (st is "focus" or "toball" or "capture" or "release")
                {
                    // 볼 관련 상태는 UpdateBall·위 단계가 끝낼 때 바뀜
                }
                else if (until > 0 && now >= until)
                {
                    ChooseNext();
                }
            }

            if (!inBall && Draw(now))  // 모습이 바뀌었을 때만 다시 그림 (볼 안에서는 창이 숨겨져 있음)
            {
                DrawSparkles();
                DrawHearts(now);
                DrawHand();
                DrawThinking();
            }
            // 통통 튀는 움직임(bob)은 그림을 다시 그리지 않고 창을 위아래로 옮겨서 표현 (CPU 절약)
            var pos = ((int)x, (int)y + winBob + sinkNow);
            if (pos != lastPos)  // 움직였을 때만 창 위치를 옮김
            {
                lastPos = pos;
                root.MovePx(pos.Item1, pos.Item2);
            }
            PlaceBubble(now);
            UpdateStatus(now);
        }
    }
}

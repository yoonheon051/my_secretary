// 그리기 (Python 판 pet/drawing.py)
using System;
using System.Collections.Generic;
using System.Linq;

namespace MySecretary
{
    public partial class Pet
    {
        static double Rnd(double v) => Math.Round(v, MidpointRounding.ToEven);

        /// 나몰빼미 그리기. 모습이 지난번과 똑같으면 다시 그리지 않고 false (CPU 절약)
        bool Draw(double now)
        {
            string st = state;
            int f = frame;
            bob = 0;
            string wings = "down", eyes = "open";
            bool zz = false;
            if (R.Next() < 0.012 * step)  // 가끔 눈 깜빡 (틱이 느릴 땐 그만큼 확률을 키움)
                blinkUntil = now + 0.15;

            if (st is "walk" or "goto" or "home" or "toball")
                bob = -Math.Abs(Math.Sin(f * 0.45)) * 4;
            else if (st == "eat")
            {
                eyes = "closed";
                bob = Math.Abs(Math.Sin(f * 0.6)) * 2.5;
            }
            else if (st == "happy")
            {
                // 신나는 포즈: 날개를 위로 활짝, 웃는 눈(^ ^), 볼터치, 반짝이는 별 (DrawSparkles)
                eyes = "happy";
                bob = -Math.Abs(Math.Sin(f * 0.3)) * 8;
                wings = (f / 4) % 3 != 0 ? "up" : "mid";
            }
            else if (st == "pet")  // 쓰다듬어 주는 중: 웃는 눈, 손에 눌려 살짝 꾹꾹 (DrawHand)
            {
                eyes = "happy";
                bob = Math.Abs(Math.Sin(f * 0.22)) * 1.5;
            }
            else if (st == "sleep")
            {
                eyes = "closed";
                zz = true;
                bob = Math.Sin(f * 0.08) * 1.2;
            }
            else if (st is "fly" or "glide" or "flutter" or "hover")
                wings = (f / (st == "glide" ? 6 : 3)) % 2 != 0 ? "up" : "mid";
            else if (st == "fall")
            {
                wings = "up";
                eyes = "wide";
            }
            else if (st == "drag")
            {
                wings = (f / 4) % 2 != 0 ? "up" : "mid";
                eyes = "wide";
            }
            else if (st == "land")
            {
                bob = 3;
                eyes = dizzy ? "dizzy" : "closed";
            }
            else if (st == "focus")  // 재우기(뽀모도로) 중: 자는 모습 그대로
            {
                eyes = "closed";
                zz = true;
                bob = Math.Sin(f * 0.08) * 1.2;
            }
            if (eyes == "open" && now < blinkUntil)
                eyes = "closed";

            // 화면에 보이는 모습을 결정하는 값들. 지난번과 같으면 그대로 둠
            winBob = (int)Rnd(bob * S);  // 창 위치로 반영 (Tick)
            var extra = ExtraPose(now);
            string sig = string.Join("|", wings, eyes, zz ? (f / 15) % 3 : -1, dir,
                hasLetter, brief != null, now < umbrellaUntil, MoodPose(wings) ?? "-",
                st is "happy" or "pet" ? f / 2 : 0,                 // 반짝이는 별, 쓰다듬는 손
                claudeBusy ? (f / 9) % 4 : -1,                       // 고민 구름의 점
                now < heartUntil ? (int)(now * 30) : 0,              // 떠오르는 하트
                st is "capture" or "release" ? (int)(travel * 30) : -1,  // 볼로 빨려 들어가는 모습
                extra == null ? "-" : $"{extra.Value.name}{extra.Value.i}");  // 따로 준 그림의 몇 번째 장
            if (sig == lastSig) return false;
            lastSig = sig;
            canvas.Clear();
            if (st is "capture" or "release")
                DrawTravel();
            else
                DrawImage(wings, eyes, zz);
            return true;
        }

        /// 신날 때 머리 주위에서 반짝이는 노란 별 두 개
        void DrawSparkles()
        {
            if (state != "happy") return;
            var c = canvas;
            int f = frame;
            double lw = Math.Max(1, Rnd(1.5 * S));
            double tp = head;
            int side = dir > 0 ? 1 : -1;
            var stars = new[]
            {
                (W / 2.0 - side * 50 * S, tp + 6 * S, 10.0, 0.0),  // 큰 별 (머리 옆, 바라보는 반대쪽)
                (W / 2.0 + side * 44 * S, tp - 4 * S, 6.0, 1.6),   // 작은 별 (머리 반대편 위)
            };
            foreach (var (cx, cy, size, phase) in stars)
            {
                double r = size * S * (0.8 + 0.25 * Math.Sin(f * 0.35 + phase));  // 반짝반짝 커졌다 작아짐
                var pts = new List<double>();
                for (int kk = 0; kk < 10; kk++)
                {
                    double a = Rad(-90 + kk * 36);
                    double rr = kk % 2 == 0 ? r : r * 0.45;
                    pts.Add(cx + rr * Math.Cos(a));
                    pts.Add(cy + rr * Math.Sin(a));
                }
                c.Polygon(pts.ToArray(), "#ffe45c", "#ff8fb8", lw);
            }
        }

        /// 놀아주기: 위에서 내려온 손이 머리를 좌우로 쓰다듬음 (손가락이 머리 위에 살짝 걸침)
        void DrawHand()
        {
            if (state != "pet") return;
            var c = canvas;
            int f = frame;
            double lw = Math.Max(1, Rnd(1.5 * S));
            string skin = "#ffe0c4", skinD = "#9a5a34";
            double cx = W / 2.0 + Math.Sin(f * 0.22) * 16 * S;
            double hy = head + 12 * S;  // 손가락 끝 높이
            c.Rect(cx - 10 * S, hy - 32 * S, cx + 10 * S, hy - 23 * S, "#8fbbe8", "#5f8fc0", lw);  // 소매
            int i = 0;
            foreach (var dx in new[] { -9, -3, 3, 9 })
            {
                int tip = i is 1 or 2 ? 3 : 1;  // 가운데 손가락이 조금 더 김
                c.Oval(cx + (dx - 3.2) * S, hy - 12 * S, cx + (dx + 3.2) * S, hy + tip * S, skin, skinD, lw);
                i++;
            }
            int side = dir > 0 ? 1 : -1;  // 엄지는 바라보는 쪽
            c.Oval(cx + side * 10 * S - 4 * S, hy - 21 * S, cx + side * 10 * S + 4 * S, hy - 8 * S, skin, skinD, lw);
            c.Oval(cx - 13 * S, hy - 25 * S, cx + 13 * S, hy - 6 * S, skin, skinD, lw);
        }

        /// Claude 가 작업 중일 때: 머리 옆에 생각 구름, 안의 점 세 개가 차례로 진해짐
        void DrawThinking()
        {
            if (!claudeBusy || state is "capture" or "release" || ExtraPose()?.name == "busy")
                return;  // 작업 중 그림이 따로 있으면 그 그림으로 알려 줌 (구름 없이)
            var c = canvas;
            int side = dir > 0 ? -1 : 1;  // 바라보는 반대쪽 머리 위
            double hx = W / 2.0, tp = head;
            string edge = "#5b6b5d", fill = "#ffffff", dotOn = Theme.UI_TEXT, dotOff = "#b9c2b6";
            // 머리에서 구름으로 이어지는 작은 동그라미 두 개
            foreach (var (dx, dy, r) in new[] { (16.0, 4.0, 2.2), (23.0, -2.0, 3.2) })
            {
                double px = hx + side * dx * S, py = tp + dy * S;
                c.Oval(px - r * S, py - r * S, px + r * S, py + r * S, fill, edge, Math.Max(1, Rnd(S)));
            }
            // 구름: 테두리용으로 조금 크게 한 번, 채우기로 한 번 (겹친 안쪽 선이 안 보이게)
            double cx = hx + side * 40 * S, cy = tp - 7 * S;
            var blobs = new[] { (-9.0, 1.0, 8.0), (0.0, -2.0, 9.0), (9.0, 1.0, 8.0), (0.0, 4.0, 7.0) };
            foreach (var (dx, dy, r) in blobs)
            {
                double rr = (r + 1.2) * S;
                c.Oval(cx + dx * S - rr, cy + dy * S - rr, cx + dx * S + rr, cy + dy * S + rr, edge);
            }
            foreach (var (dx, dy, r) in blobs)
            {
                double rr = r * S;
                c.Oval(cx + dx * S - rr, cy + dy * S - rr, cx + dx * S + rr, cy + dy * S + rr, fill);
            }
            int phase = (frame / 9) % 4;  // 0~2: 점 하나씩, 3: 셋 다
            int i = 0;
            foreach (var dx in new[] { -7, 0, 7 })
            {
                bool on = phase == 3 || phase == i;
                double r = (on ? 2.1 : 1.7) * S;
                c.Oval(cx + dx * S - r, cy + 1 * S - r, cx + dx * S + r, cy + 1 * S + r, on ? dotOn : dotOff);
                i++;
            }
        }

        void DrawHearts(double now)
        {
            if (now >= heartUntil) return;
            double t = 1 - (heartUntil - now) / 1.2;  // 0 → 1
            double hy = head + 4 * S - t * 16 * S;
            int i = 0;
            foreach (var dx in new[] { -14, 16 })
            {
                DrawHeart(W / 2.0 + dx * S, hy - i * 5 * S, (5 + i * 1.5) * S);
                i++;
            }
        }

        /// 머리 위 z (글자 대신 선으로 그림)
        void DrawZ(double cx, double cy, double size, string color, Painter c = null)
        {
            double h = size / 2;
            (c ?? canvas).Line(new[] { cx - h, cy - h, cx + h, cy - h, cx - h, cy + h, cx + h, cy + h },
                color, Math.Max(1, Rnd(size / 3.5)), false, "butt", "miter");
        }

        void DrawHeart(double cx, double cy, double size)
        {
            double r = size / 2;
            var c = canvas;
            c.Oval(cx - size, cy - r * 1.6, cx, cy + r * 0.4, "#ff5a7a");
            c.Oval(cx, cy - r * 1.6, cx + size, cy + r * 0.4, "#ff5a7a");
            c.Polygon(new[] { cx - size + 1, cy - r * 0.2, cx + size - 1, cy - r * 0.2, cx, cy + size * 1.1 }, "#ff5a7a");
        }

        /// 비 예보일 때 머리 위에 드는 우산. (x0, y0, bw, bh) 는 몸통 그림이 차지하는 영역
        void DrawUmbrella(double x0, double y0, double bw, double bh, string line)
        {
            if (T.Now() >= umbrellaUntil) return;
            var c = canvas;
            double lw = Math.Max(1, Rnd(1.5 * S));
            double cx = x0 + bw * 0.12;  // 늘 화면 왼쪽 옆으로 비껴서 (눈을 안 가리게)
            double r = bw * 0.5;
            double tp = y0 - r * 0.3;  // 머리 위에 살짝 걸치게
            // 손잡이: 캐노피 가운데에서 어깨까지 내려와 J 모양으로 굽음
            double hy = y0 + bh * 0.62, hook = 6 * S;
            c.Line(new[] { cx, tp + r * 0.5, cx, hy }, "#5a3d24", Rnd(2.5 * S));
            c.Line(new[] { cx, hy, cx, hy + 4 * S, cx + hook, hy + 6 * S, cx + hook * 1.6, hy + 2 * S }, "#5a3d24", Rnd(2.5 * S), true, "round");
            // 캐노피: 반원에서 아래 가장자리를 물결 모양으로 파냄
            System.Windows.Media.Geometry g = Painter.ArcGeom(cx - r, tp, cx + r, tp + r * 1.1, 0, 180, "pieslice");
            double bse = tp + r * 0.55;
            for (int i = 0; i < 4; i++)
            {
                double a0 = cx - r + i * r / 2;
                var cut = new System.Windows.Media.EllipseGeometry(new System.Windows.Rect(
                    new System.Windows.Point(a0, bse - r * 0.12), new System.Windows.Point(a0 + r / 2, bse + r * 0.12)));
                g = new System.Windows.Media.CombinedGeometry(System.Windows.Media.GeometryCombineMode.Exclude, g, cut);
            }
            c.Geo(g, "#4caf50", line, lw);
            foreach (var dx in new[] { -r / 2, 0, r / 2 })
                c.Line(new[] { cx, tp + 1, cx + dx, bse - r * 0.1 }, "#2e7d32", 1);
            c.Line(new[] { cx, tp - 4 * S, cx, tp + 2 }, line, lw);  // 꼭지
        }

        /// 부리 끝(bx, by)에 물고 있는 오전 브리핑 신문
        void DrawPaper(double bx, double by, string line)
        {
            var c = canvas;
            double w = 30 * S, h = 20 * S;
            double cx = bx, cy = by + h * 0.35;
            double a = Rad(dir < 0 ? -8 : 8), ca = Math.Cos(a), sa = Math.Sin(a);
            double[] Rot(params (double x, double y)[] pts) => pts.SelectMany(p => new[] { cx + p.x * ca - p.y * sa, cy + p.x * sa + p.y * ca }).ToArray();
            double lw = Math.Max(1, Rnd(1.5 * S));
            c.Polygon(Rot((-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)), "#fbf7ec", line, lw);
            c.Polygon(Rot((-w / 2 + 3 * S, -h / 2 + 3 * S), (-w / 2 + 12 * S, -h / 2 + 3 * S), (-w / 2 + 12 * S, -h / 2 + 9 * S), (-w / 2 + 3 * S, -h / 2 + 9 * S)),
                "#4caf50");  // 사진 자리
            int i = 0;
            foreach (var yy in new[] { -h / 2 + 4 * S, -h / 2 + 7.5 * S, -h / 2 + 12 * S, -h / 2 + 15.5 * S })
            {
                double x0 = -w / 2 + (i < 2 ? 14 * S : 3 * S);
                c.Line(Rot((x0, yy), (w / 2 - 3 * S, yy)), "#8a8173", Math.Max(1, Rnd(S)));
                i++;
            }
        }

        /// 부리 끝(bx, by)에 물고 있는 편지봉투
        void DrawLetter(double bx, double by, string line)
        {
            var c = canvas;
            double w = 24 * S, h = 16 * S;
            double cx = bx, cy = by + h * 0.3;
            double a = Rad(dir < 0 ? -10 : 10), ca = Math.Cos(a), sa = Math.Sin(a);
            double[] Rot(params (double x, double y)[] pts) => pts.SelectMany(p => new[] { cx + p.x * ca - p.y * sa, cy + p.x * sa + p.y * ca }).ToArray();
            double lw = Math.Max(1, Rnd(1.5 * S));
            c.Polygon(Rot((-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)), "#fffdf6", line, lw);
            c.Line(Rot((-w / 2, -h / 2), (0, h * 0.12), (w / 2, -h / 2)), line, lw);
            var s = Rot((0, h * 0.12));
            double r = 2.8 * S;
            c.Oval(s[0] - r, s[1] - r, s[0] + r, s[1] + r, "#e53935");
        }

        void DrawCarried(double bx, double by, string line)
        {
            if (brief != null) DrawPaper(bx, by, line);
            else DrawLetter(bx, by, line);
        }

        /// 자는 모습 (character_sleep.png) + 머리 위 z
        void DrawSleeping(double ox, double oy, bool flip, string line)
        {
            var c = canvas;
            var im = flip ? imgSleepFlip : imgSleep;
            double nw = im.W, nh = im.H;
            double x0 = ox + (iw - nw) / 2;  // 가운데 맞춤
            // 오려낸 자는 그림: 흰 배는 배경과 함께 지워졌으므로 그림 뒤에 타원으로 채움
            double y0 = oy + ih - nh - 4 * S;
            c.Oval(x0 + nw * 0.2, y0 + nh * 0.62, x0 + nw * 0.8, y0 + nh + 5 * S, "#ececea", line, Math.Max(1, Rnd(1.5 * S)));
            c.Image(im, x0, y0);
            double bx = (flip ? 0.38 : 0.62) * nw, by = 0.62 * nh;  // 그림 속 입 위치
            if (brief != null || hasLetter)  // 자면서도 물고 있는 신문·편지
                DrawCarried(x0 + bx, y0 + by, line);
            DrawSleepZ(x0 + nw * (flip ? 0.82 : 0.18), y0 - 2 * S, line);
        }

        /// 배고픔·기분에 따른 모습 이름 (없으면 null). 날개를 접은 평소 자세일 때만
        string MoodPose(string wings = "down")
        {
            if (wings != "down" || state is "eat" or "happy" or "sleep" or "pet") return null;
            if (full <= Cfg.HUNGRY_AT && (poseImgs.ContainsKey("hungry") || poseOverlay.ContainsKey("hungry"))) return "hungry";
            if (mood <= Cfg.GRUMPY_AT && (poseImgs.ContainsKey("grumpy") || poseOverlay.ContainsKey("grumpy"))) return "grumpy";
            return null;
        }

        /// 배고픈 모습 / 뾰로통한 모습 그림으로 그리기
        void DrawMoodPose(string pose, double ox, double oy, bool flip, string line)
        {
            var c = canvas;
            var im = flip ? poseImgs[pose].right : poseImgs[pose].left;
            var info = Cfg.POSE_INFO.TryGetValue(pose, out var pi) ? pi : (bx: 0.5, by: 0.5, feet: false);
            double hw = im.W, hh = im.H;
            double x0 = ox + (iw - hw) / 2;
            double footRoom = info.feet ? 6 * S : 0;
            double y0 = oy + ih - hh - footRoom;  // 바닥 위에 서도록 아래 맞춤
            if (info.feet)  // 사진에서 발이 가려져 있던 그림은 뒤에 작은 주황 발을 그림
            {
                foreach (var fx in new[] { 0.36, 0.62 })
                {
                    double cx = x0 + hw * fx;
                    c.Oval(cx - 6 * S, y0 + hh - 4 * S, cx + 6 * S, y0 + hh + 6 * S, Cfg.FOOT, "#221e1c", Math.Max(1, Rnd(S)));
                }
            }
            c.Image(im, x0, y0);
            if (brief != null || hasLetter)
            {
                double bx = info.bx, by = info.by;
                if (flip) bx = 1 - bx;
                DrawCarried(x0 + bx * hw, y0 + by * hh, line);
            }
            DrawUmbrella(ox, oy, iw, ih, line);
        }

        /// 머리 위에 하나씩 늘어나는 z
        void DrawSleepZ(double zx, double zy, string line)
        {
            for (int i = 0; i < (frame / 15) % 3 + 1; i++)
                DrawZ(zx + i * 7 * S, zy - i * 7 * S, (6 + i * 2) * S, line);
        }

        /// 입 위치(cfg.Mouth)에 입 모양을 덧그림: open 벌린 입 / frown 삐죽 / flat 일자 / smile 웃음
        void DrawMouth(string shape, double ox, double oy, bool flip, string line)
        {
            var anchor = cfg.Mouth;
            if (anchor == null) return;
            var c = canvas;
            double mxp = anchor[0], myp = anchor[1];
            if (flip) mxp = iw - mxp;
            var box = cfg.MouthBox;  // 평소 그림에 입이 그려져 있으면 그 자리를 얼굴 색으로 먼저 덮음
            if (box != null)
            {
                double bx0 = box[0], by0 = box[1], bx1 = box[2], by1 = box[3];
                if (flip) (bx0, bx1) = (iw - bx1, iw - bx0);
                c.Rect(ox + bx0, oy + by0, ox + bx1, oy + by1, cfg.Face ?? Cfg.CREAM);
            }
            double px = ox + mxp, py = oy + myp, kk = ih / 110.0 * S;
            double w = Math.Max(1, Rnd(2 * kk));
            if (shape == "open")
            {
                c.Oval(px - 4 * kk, py - 3 * kk, px + 4 * kk, py + 5 * kk, "#3b2a2a", line, 1);
                c.Oval(px - 2.4 * kk, py + 1.2 * kk, px + 2.4 * kk, py + 4.4 * kk, "#e8776d");
            }
            else if (shape == "frown")
                c.Line(new[] { px - 4.5 * kk, py + 1.5 * kk, px, py - 1.5 * kk, px + 4.5 * kk, py + 1.5 * kk }, line, w, true, "round");
            else if (shape == "smile")
                c.Line(new[] { px - 4.5 * kk, py - 1.5 * kk, px, py + 2 * kk, px + 4.5 * kk, py - 1.5 * kk }, line, w, true, "round");
            else  // flat
                c.Line(new[] { px - 4 * kk, py, px + 4 * kk, py }, line, w, false, "round");
        }

        /// 따로 준 그림으로 그릴 모습: 밥 먹는 중이면 eat, Claude 가 작업 중이면 busy. 그림이 없으면 null
        (string name, int i, (Img left, Img right) frame)? ExtraPose(double? now = null)
        {
            string name;
            if (state == "eat") name = "eat";
            else if (claudeBusy && !(state is "sleep" or "focus" or "pet" or "capture" or "release")) name = "busy";
            else return null;
            var frames = name == "eat" ? imgEat : imgBusy;
            if (frames.Count == 0) return null;
            int i = (int)((now ?? T.Now()) * 1000 / poseMs.GetValueOrDefault(name, 120)) % frames.Count;
            return (name, i, frames[i]);
        }

        /// 지금 여러 장짜리 그림을 넘기며 보여 주는 중인지
        bool AnimatedPose()
        {
            var e = ExtraPose();
            return e != null && (e.Value.name == "eat" ? imgEat : imgBusy).Count > 1;
        }

        void DrawImage(string wings, string eyes, bool zz)
        {
            var c = canvas;
            double ox = mx, oy = mt;
            string line = cfg.Outline ?? Cfg.EYE;
            double lw = Math.Max(1, Rnd(1.5 * S));
            bool flip = dir > 0;
            string mouth = null;
            var extra = ExtraPose();
            if (extra != null)  // 밥 먹는·Claude 작업 중 그림이 따로 있으면 그 그림 (발밑·가운데 맞춤)
            {
                var im = flip ? extra.Value.frame.right : extra.Value.frame.left;
                c.Image(im, ox + (iw - im.W) / 2.0, oy + ih - im.H);
                DrawUmbrella(ox, oy, iw, ih, line);
                return;
            }
            if (zz)
            {
                if (imgSleep != null)
                {
                    DrawSleeping(ox, oy, flip, line);
                    return;
                }
                var spec = poseOverlay.GetValueOrDefault("sleep");  // 자는 그림이 없으면 평소 그림에 눈만 감김
                eyes = spec?.Eyes ?? "closed";
                mouth = spec?.Mouth;
            }
            else
            {
                string pose = MoodPose(wings);
                if (pose != null && poseImgs.ContainsKey(pose))
                {
                    DrawMoodPose(pose, ox, oy, flip, line);
                    return;
                }
                if (pose != null)  // 그림 파일 없이 눈·입 모양만 바꾸는 모습
                {
                    var spec = poseOverlay[pose];
                    eyes = spec.Eyes ?? eyes;
                    mouth = spec.Mouth;
                }
            }
            c.Image(flip ? imgFlip : img, ox, oy);

            // 날개 (몸 앞에 그려서 몸통 옆부분을 살짝 덮게)
            if (wings != "down" && hasWings)
            {
                double angle = Wings.WING_ANGLES[wings];
                double kk = ih / 110.0 * S;
                double sx = ox + Wings.WING_SHOULDER * kk, sy = oy + 0.55 * ih;  // 왼쪽 어깨
                double a = Rad(angle), ca = Math.Cos(a), sa = Math.Sin(a);

                (double[] left, double[] right) Place((double x, double y)[] shape)
                {
                    var left = new List<double>();
                    foreach (var (px, py) in shape)
                    {
                        left.Add(sx + (px * ca - py * sa) * kk);
                        left.Add(sy + (px * sa + py * ca) * kk);
                    }
                    var right = left.Select((v, i) => i % 2 == 0 ? 2 * ox + iw - v : v).ToArray();
                    return (left.ToArray(), right);
                }

                double[] Edge(double[] p, int first, int last)
                {
                    // 다각형 곡선 중 first~last 점 구간만 같은 곡선으로 따라 그리기
                    // (곡선은 이웃한 두 점의 중간을 지나므로 양 끝은 중간점에서 시작/끝)
                    var pts = Enumerable.Range(0, p.Length / 2).Select(i => (x: p[2 * i], y: p[2 * i + 1])).ToList();
                    (double, double) Mid((double x, double y) u, (double x, double y) v) => ((u.x + v.x) / 2, (u.y + v.y) / 2);
                    var seq = new List<(double, double)> { Mid(pts[first - 1], pts[first]) };
                    seq.AddRange(pts.Skip(first).Take(last - first + 1).Select(q => (q.x, q.y)));
                    seq.Add(Mid(pts[last], pts[last + 1]));
                    return seq.SelectMany(q => new[] { q.Item1, q.Item2 }).ToArray();
                }

                foreach (var (shape, color, (first, last)) in new[]
                {
                    (Wings.WING_SHAPE, cfg.Wing ?? Cfg.BROWN, Wings.WING_SHAPE_EDGE),
                    (Wings.WING_GREEN, cfg.WingGreen ?? Cfg.LEAF, Wings.WING_GREEN_EDGE),
                })
                {
                    var (l, r) = Place(shape);
                    foreach (var p in new[] { l, r })
                    {
                        // 몸에 겹치는 뿌리 쪽은 테두리 없이 칠하고, 바깥 가장자리에만 테두리
                        c.Polygon(p, color, "", 1, true);
                        c.Line(Edge(p, first, last), line, lw, true, "round", "round");
                    }
                }
            }

            // 표정 덧그리기
            if (eyes is "closed" or "dizzy" or "happy" or "squint" or "half")
            {
                foreach (var e in cfg.Eyes)
                {
                    double x0 = e[0], y0 = e[1], x1 = e[2], y1 = e[3];
                    if (flip) (x0, x1) = (iw - x1, iw - x0);
                    bool leftEye = (x0 + x1) / 2 < iw / 2.0;  // 화면에서 왼쪽 눈인지
                    string face = cfg.Face ?? Cfg.CREAM;
                    if (eyes == "half")  // 반쯤 감긴 눈: 눈 위쪽을 눈꺼풀로 덮고, 안쪽(얼굴 가운데 쪽)이 더 내려오게
                    {
                        double hh = y1 - y0;
                        double loIn = y0 + hh * 0.62, loOut = y0 + hh * 0.36;
                        var (ya, yb) = leftEye ? (loOut, loIn) : (loIn, loOut);
                        c.Polygon(new[] { ox + x0 - 1, oy + y0 - 2, ox + x1 + 1, oy + y0 - 2, ox + x1 + 1, oy + yb, ox + x0 - 1, oy + ya }, face);
                        c.Line(new[] { ox + x0 - 1, oy + ya, ox + x1 + 1, oy + yb }, line, Rnd(2 * S), false, "round");
                        continue;
                    }
                    c.Oval(ox + x0 - 1, oy + y0 - 1, ox + x1 + 1, oy + y1 + 1, face);
                    if (eyes == "squint")  // 질끈 감은 눈: 왼쪽 눈은 > , 오른쪽 눈은 <
                    {
                        double ym = oy + (y0 + y1) / 2;
                        var (xa, xb) = leftEye ? (ox + x0, ox + x1) : (ox + x1, ox + x0);
                        c.Line(new[] { xa, oy + y0 + 3 * S, xb, ym, xa, oy + y1 - 3 * S }, line, Rnd(2.2 * S), false, "round", "round");
                    }
                    else if (eyes == "happy")
                    {
                        // 웃는 눈 ^ 과 눈 아래 바깥쪽 분홍 볼터치
                        double my = oy + (y0 + y1) / 2 + 1 * S;
                        c.Line(new[] { ox + x0, my + 3 * S, ox + (x0 + x1) / 2, my - 4 * S, ox + x1, my + 3 * S }, line, Rnd(2.2 * S), true, "round");
                        double outer = (x0 + x1) / 2 < iw / 2.0 ? x0 : x1;
                        double bx = ox + outer + (outer == x0 ? -2 : 2) * S;
                        double by = oy + y1 + 2 * S;
                        c.Oval(bx - 5 * S, by - 2.5 * S, bx + 5 * S, by + 2.5 * S, "#ffa3bb");
                    }
                    else if (eyes == "closed")
                    {
                        double my = oy + (y0 + y1) / 2 + 2 * S;
                        c.Line(new[] { ox + x0, my - 2 * S, ox + (x0 + x1) / 2, my + 1 * S, ox + x1, my - 2 * S }, line, Rnd(2 * S), true, "round");
                    }
                    else  // dizzy: X 눈
                    {
                        c.Line(new[] { ox + x0, oy + y0 + 4, ox + x1, oy + y1 - 4 }, line, Rnd(2 * S));
                        c.Line(new[] { ox + x1, oy + y0 + 4, ox + x0, oy + y1 - 4 }, line, Rnd(2 * S));
                    }
                }
            }

            if (mouth != null && mouth != "none")
                DrawMouth(mouth, ox, oy, flip, line);

            if (brief != null || hasLetter)
            {
                double bx = cfg.Beak?[0] ?? iw / 2.0, by = cfg.Beak?[1] ?? ih * 0.43;
                if (flip) bx = iw - bx;
                DrawCarried(ox + bx, oy + by, line);
            }

            DrawUmbrella(ox, oy, iw, ih, line);

            if (zz)
            {
                int phase = (frame / 15) % 3;
                for (int i = 0; i <= phase; i++)
                    DrawZ(ox + iw - 8 * S + i * 7 * S, oy - 2 * S - i * 7 * S, (6 + i * 2) * S, line);
            }
        }
    }
}

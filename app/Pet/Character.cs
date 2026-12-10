// 포켓몬 그림·눈입 위치·볼 단계 불러오기 (Python 판 pet/character.py)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MySecretary
{
    public partial class Pet
    {
        Img img, imgFlip;
        double charScale = 1.0;  // 원본 그림을 줄인 비율 (밥 먹는 그림도 같은 비율로 줄임)
        CharCfg cfg;
        int iw, ih;
        bool hasWings, hasBall;
        Dictionary<bool, List<Img>> imgTravel;  // 볼로 빨려 들어갈 때 쓰는 점점 작아지는 그림들 {오른쪽 보는지: [그림들]}
        Img imgSleep, imgSleepFlip;
        Dictionary<string, (Img left, Img right)> poseImgs;
        Dictionary<string, PoseSpec> poseOverlay;
        (int level, string name)[] BALL_TIERS;
        string[][] BALL_COLORS;
        string[] BALL_STYLES;
        int mx, mt;
        public int W, H;
        int foot, head;
        List<(Img left, Img right)> imgEat = new(), imgBusy = new();
        Dictionary<string, int> poseMs = new();
        int loadGen;

        /// 지금 함께하는 포켓몬(species)의 그림·눈입 위치·볼 단계를 불러옴
        void LoadCharacter()
        {
            var sp = species;
            var im = Img.Load(sp.Image);
            var c = sp.Cfg.Clone();
            int h0 = im.H;
            charScale = 1.0;
            if (!sp.Builtin && h0 > Species.TARGET_H * 1.15)  // 큰 그림은 기준 높이로 줄이고 눈·입 좌표도 같은 비율로
            {
                im = im.Scaled((double)Species.TARGET_H / h0);
                double scale = charScale = (double)Species.TARGET_H / h0;
                c.Eyes = c.Eyes.Select(e => e.Select(v => v * scale).ToArray()).ToList();
                if (c.Mouth != null) c.Mouth = c.Mouth.Select(v => v * scale).ToArray();
                if (c.Beak != null) c.Beak = c.Beak.Select(v => v * scale).ToArray();
                if (c.MouthBox != null) c.MouthBox = c.MouthBox.Select(v => v * scale).ToArray();
            }
            img = im;
            cfg = c;
            iw = img.W;
            ih = img.H;
            hasWings = sp.Wings;
            hasBall = sp.HasBall;  // 거짓이면 몬스터볼(집·볼 단계·볼 안에서 자기) 없이 제자리에서 잠
            // 오른쪽으로 갈 때 쓸 좌우반전 그림 (원본은 왼쪽을 보고 있음)
            imgFlip = img.Flip();
            imgTravel = new();
            foreach (var (flip, src) in new[] { (false, img), (true, imgFlip) })
            {
                var steps = new List<Img>();
                foreach (var (z, kk) in TRAVEL_SCALES)
                    steps.Add(z == kk ? src : src.Scaled((double)z / kk));
                imgTravel[flip] = steps;
            }
            var poses = sp.Poses;
            // 자는 모습 그림 (있을 때만). 그림 속 포켓몬은 오른쪽을 보고 있음. 없으면 평소 그림에 눈을 감겨 그림
            imgSleep = imgSleepFlip = null;
            string sleepPath = poses.TryGetValue("sleep", out var sl) ? sl.Image : null;
            var right = Img.TryLoad(sleepPath);
            if (right != null)
            {
                imgSleepFlip = right;      // flip(오른쪽 볼 때) → 원본
                imgSleep = right.Flip();
            }
            // 기분·배고픔에 따른 모습 (그림은 모두 왼쪽을 봄): {이름: (왼쪽 볼 때, 오른쪽 볼 때)}
            // 그림 파일이 없으면 poseOverlay 의 눈·입 모양으로 평소 그림 위에 덧그림
            poseImgs = new();
            poseOverlay = new();
            foreach (var name in new[] { "hungry", "grumpy" })
            {
                var spec = poses.TryGetValue(name, out var ps) ? ps : null;
                var left = Img.TryLoad(spec?.Image);
                if (left != null)
                {
                    poseImgs[name] = (left, left.Flip());
                    continue;
                }
                if (!sp.Builtin && spec != null)
                    poseOverlay[name] = spec;
            }
            if (imgSleep == null && poses.TryGetValue("sleep", out var sspec))
                poseOverlay["sleep"] = sspec;
            // 이 포켓몬의 볼 단계
            var balls = sp.Balls;
            BALL_TIERS = balls.Select(b => (b.Level, b.Name)).ToArray();
            BALL_COLORS = balls.Select(b => b.Colors).ToArray();
            BALL_STYLES = balls.Select(b => b.Style).ToArray();
            // 날개 펼칠 자리: 날개 끝이 가장 멀리 나가는 자세 + 테두리 두께·곡선 여유 4px (날개 없는 포켓몬은 여유만)
            if (hasWings)
                mx = (int)Math.Ceiling(Wings.Reach() * S * ih / 110) + (int)(4 * S);
            else  // 날개가 없으면 우산(비 올 때)이 잘리지 않을 만큼만
                mx = Math.Max((int)(16 * S), (int)Math.Ceiling(iw * 0.38 + 4 * S));
            mt = (int)(20 * S);  // zZ 표시할 자리
            if (!hasWings)  // 우산 꼭대기가 잘리지 않게
                mt = Math.Max(mt, (int)Math.Ceiling(iw * 0.15 + 9 * S));
            W = iw + 2 * mx;
            H = mt + ih + (int)(4 * S);
            foot = mt + ih;
            head = mt;
            // 밥 먹는 모습(eat)·Claude 작업 중 모습(busy) 그림 (있을 때만, 왼쪽을 봄)
            // 평소 그림과 같은 비율로 줄이고, 창보다 크면 창에 맞춤. 첫 장만 바로 읽고 나머지는 조금씩 (줄이는 데 시간이 걸려서)
            imgEat = new();
            imgBusy = new();
            poseMs = new();
            loadGen++;
            var pending = new List<(string, string)>();
            foreach (var name in new[] { "eat", "busy" })
            {
                var spec = poses.TryGetValue(name, out var ps) ? ps : null;
                poseMs[name] = spec?.Ms ?? 120;
                var frames = spec?.Frames ?? new List<string>();
                for (int i = 0; i < frames.Count; i++)
                {
                    if (i == 0) LoadPoseFrame(name, frames[i]);
                    else pending.Add((name, frames[i]));
                }
            }
            if (pending.Count > 0)
            {
                int gen = loadGen;
                After(50, () => LoadPoseFrames(gen, pending));
            }
        }

        void LoadPoseFrame(string name, string path)
        {
            var left = Img.TryLoad(path);
            if (left == null) return;
            double kk = Math.Min(charScale, Math.Min((double)W / left.W, (double)(H - (int)(4 * S)) / left.H));
            if (kk < 0.98) left = left.Scaled(kk);
            (name == "eat" ? imgEat : imgBusy).Add((left, left.Flip()));
        }

        /// 남은 프레임을 한 장씩 읽음 (한꺼번에 읽으면 그동안 화면이 멈춤)
        void LoadPoseFrames(int gen, List<(string name, string path)> pending)
        {
            if (gen != loadGen || pending.Count == 0) return;
            LoadPoseFrame(pending[0].name, pending[0].path);
            if (pending.Count > 1)
                After(30, () => LoadPoseFrames(gen, pending.Skip(1).ToList()));
        }
    }
}

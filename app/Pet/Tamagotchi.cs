// 배부름·기분·친밀도 수치와 저장 (Python 판 pet/tamagotchi.py)
using System;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;

namespace MySecretary
{
    public partial class Pet
    {
        double full = 80, mood = 80, affection;
        int? ballPick;          // 상태 카드에서 고른 볼 단계 (null 이면 얻은 볼 중 가장 높은 볼)
        string briefSeen;       // 마지막으로 연 오전 브리핑 메일 UID (다시 켜도 또 알리지 않게)
        bool briefAutoSaved = true, briefAppSaved = true, shutdownSaved = true;
        string greetDay;        // 출근 인사를 한 날짜 (하루 한 번)
        string lastBriefUrl;    // 마지막으로 받은 브리핑 링크 ('다시 열기'용)
        string weatherSaid;     // 퇴근길 날씨를 말한 날짜 (하루 한 번만)

        static int? IntOrNull(JsonNode n)
            => n is JsonValue v && v.TryGetValue<double>(out var d) && d == Math.Floor(d) ? (int)d : null;

        void LoadPet()
        {
            full = mood = 80;
            affection = 0;
            ballPick = null;
            var d = J.ReadFile(Cfg.SAVE_JSON);
            if (d == null || !J.Has(d, "t")) return;
            try
            {
                // 꺼 둔 동안 지난 시간 중 평일만 계산 (휴일은 그대로)
                double away = WorkdaySeconds(J.Num(d, "t"), T.Now()) / Cfg.UNIT;
                // 포켓몬마다 따로 저장: pets[id] = {full, mood, affection}. 예전 저장 파일(한 마리)은 나몰빼미 기록으로 이어받음
                pets = new();
                if (d["pets"] is JsonObject ps)
                {
                    foreach (var kv in ps)
                        if (kv.Value is JsonObject o) pets[kv.Key] = (JsonObject)o.DeepClone();
                }
                else
                {
                    pets[Species.ROWLET_ID] = new JsonObject
                    {
                        ["full"] = J.Num(d, "full", 80), ["mood"] = J.Num(d, "mood", 80), ["affection"] = J.Num(d, "affection", 0),
                    };
                }
                var cur = pets.TryGetValue(speciesId, out var c) ? c : new JsonObject { ["full"] = 80.0, ["mood"] = 80.0, ["affection"] = 0.0 };
                double cf = J.Num(cur, "full", 80), cm = J.Num(cur, "mood", 80);
                // 꺼 둔 동안에도 줄어들지만, 너무 비참해지지 않게 15에서 멈춤
                full = Math.Max(Math.Min(cf, 15), cf - away * Cfg.FULL_DECAY);
                mood = Math.Max(Math.Min(cm, 15), cm - away * Cfg.MOOD_DECAY);
                affection = J.Num(cur, "affection", 0);
                ballPick = IntOrNull(cur["ball"]);
                briefSeen = J.Str(d, "brief_seen");
                briefAutoSaved = J.Bool(d, "brief_auto", true);
                briefAppSaved = J.Bool(d, "brief_in_app", true);
                shutdownSaved = J.Bool(d, "auto_shutdown", true);
                lastBriefUrl = J.Str(d, "last_brief_url");
                weatherSaid = J.Str(d, "weather_said");
                pomoDay = J.Str(d, "pomo_day");
                pomoCount = (int)J.Num(d, "pomo_count", 0);
                greetDay = J.Str(d, "greet_day");
            }
            catch (Exception) { }
        }

        void SavePet()
        {
            try
            {
                pets[speciesId] = new JsonObject { ["full"] = full, ["mood"] = mood, ["affection"] = affection, ["ball"] = ballPick };
                var petsJ = new JsonObject();
                foreach (var kv in pets) petsJ[kv.Key] = kv.Value.DeepClone();
                var d = new JsonObject
                {
                    ["species"] = speciesId, ["pets"] = petsJ,
                    ["full"] = full, ["mood"] = mood, ["affection"] = affection,
                    ["brief_seen"] = briefSeen, ["brief_auto"] = briefAutoVar?.Get() ?? briefAutoSaved,
                    ["brief_in_app"] = briefAppVar?.Get() ?? briefAppSaved, ["last_brief_url"] = lastBriefUrl,
                    ["auto_shutdown"] = shutdownVar?.Get() ?? shutdownSaved,
                    ["weather_said"] = weatherSaid,
                    ["pomo_day"] = pomoDay, ["pomo_count"] = pomoCount,
                    ["greet_day"] = greetDay,
                    ["t"] = T.Now(),
                };
                string tmp = Cfg.SAVE_JSON + ".tmp";  // 쓰다가 꺼져도 저장 파일이 깨지지 않게 임시 파일에 쓰고 바꿔 끼움
                File.WriteAllText(tmp, d.ToJsonString(), new UTF8Encoding(false));
                File.Move(tmp, Cfg.SAVE_JSON, true);
            }
            catch (Exception) { }
        }

        int Level() => 1 + (int)Math.Floor(affection / 10);

        bool Gain(double fullD = 0, double moodD = 0, double affD = 0)
        {
            int before = Level();
            full = Math.Max(0, Math.Min(100, full + fullD));
            mood = Math.Max(0, Math.Min(100, mood + moodD));
            affection += affD;
            if (moodD > 0 || affD > 0)
                heartUntil = T.Now() + 1.2;
            if (Level() > before)
            {
                int oldT = BallTier(), newT = BallUnlocked();
                if (newT != BallUnlocked(before) && hasBall)  // 새 볼을 얻음: 빛줄기와 함께 새 볼로
                {
                    ballPick = null;  // 골라 둔 볼이 있어도 새로 얻은 볼로 바꿔 줌 (상태 카드에서 다시 고를 수 있음)
                    Say($"친밀도가 Lv.{Level()}이 됐어요!\n{BALL_TIERS[oldT].name}이 {BALL_TIERS[newT].name}로 바뀌었어요!", 8);
                    ballFx ??= new Fx { Kind = "flash", T0 = T.Now() };
                    ballSig = null;
                }
                else
                {
                    Say($"친밀도가 Lv.{Level()}이 됐어요!", 4);
                }
                return true;
            }
            return false;
        }

        void Feed()
        {
            if (Items.Count > 0)
                Say("아직 열매가 남아 있어요!", 2);
            else if (full >= 95)
                Say("배불러요! 나중에 먹을래요.", 3);
            else if (imgEat.Count > 0)  // 밥 먹는 그림이 따로 있는 캐릭터: 열매 없이 그 자리에서 바로 먹음
                EatNow();
            else
            {
                if (roamVar.Get())
                {
                    double ix = x + W / 2.0 + R.Sign() * R.U(80, 200) * S;
                    ix = Math.Min(Math.Max(ix, Left), Right - 20 * S);
                    Items.Add(new Item(this, ix, top));
                }
                else  // 볼 오른쪽에 밥그릇이 나타나고, 그 위에 열매가 떨어짐
                {
                    ShowBowl();
                    int size = (int)(20 * S);
                    Items.Add(new Item(this, bowlCx - size / 2.0, homeArea.T, bowlRest));
                }
                Restack();
            }
        }

        const double EAT_SEC = 2.5;  // 열매 없이 바로 먹을 때 먹는 시간

        void EatNow()
        {
            if (state is "fly" or "glide" or "flutter" or "hover" or "fall" or "drag")
            {
                Say("날고 있어서 먹을 수 없어요.\n내려앉으면 다시 주세요!", 3);
                return;
            }
            if (state == "focus")
            {
                Say("쿨쿨... (자는 중이에요. 깨운 다음에 주세요)", 3);
                return;
            }
            if (state == "eat") return;
            SetState("eat", EAT_SEC);
            if (!Gain(30, 5, 2))
                Say(R.Choice(new[] { "냠냠!", "맛있어요!", "도시락 최고!" }), EAT_SEC);
        }

        const double PET_SEC = 3.0;  // 놀아주기(쓰다듬기) 시간

        /// 놀아주기: 손이 나타나 머리를 쓰다듬어 줌. 끝까지 쓰다듬으면 기분·친밀도가 오름
        void Play()
        {
            if (state is "fly" or "glide" or "flutter" or "hover" or "fall" or "drag")
            {
                Say("날고 있어서 쓰다듬을 수 없어요.\n내려앉으면 다시 해 주세요!", 3);
                return;
            }
            if (state == "focus")
            {
                Say("쿨쿨... (자는 중이에요. 깨운 다음에 쓰다듬어 주세요)", 3);
                return;
            }
            if (state == "pet") return;
            SetState("pet", PET_SEC + 0.5);
            Say(R.Choice(new[] { "헤헤, 간지러워요!", "기분 좋아요~♥", "더 쓰다듬어 주세요!" }), 2);
            After((int)(PET_SEC * 1000), PetDone);
        }

        void PetDone()
        {
            if (state != "pet") return;  // 쓰다듬는 도중에 집어 들었으면 그만
            SetState("happy", 1.2);
            if (!Gain(0, 25, 2))
                Say(R.Choice(new[] { "기분 최고예요!", "또 쓰다듬어 주세요!", "좋아요, 좋아요!" }), 2);
        }
    }
}

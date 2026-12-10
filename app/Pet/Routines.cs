// 퇴근길 날씨·정해진 시간의 신나는 포즈·Claude Code 상태·재우기 타이머
// (Python 판 pet/routines.py, claude_link.py, pomodoro.py)
using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace MySecretary
{
    public partial class Pet
    {
        // ---------- 퇴근길 날씨 ----------
        void FetchWeather(bool scheduled = false)
        {
            if (weatherBusy) return;
            weatherBusy = true;
            new Thread(() =>
            {
                try { weatherQ.Enqueue((Weather.FetchCommute(), null, scheduled)); }
                catch (Exception e) { weatherQ.Enqueue((null, e, scheduled)); }
            }) { IsBackground = true }.Start();
        }

        /// 지금 비가 오면 우산을 계속 듦 (자는 중에도). 확인할 때마다 우산 시간을 연장
        void UpdateRain(double now)
        {
            if (now >= rainCheckAt && !rainBusy)
            {
                rainBusy = true;
                rainCheckAt = now + Cfg.RAIN_CHECK_MIN * 60;
                new Thread(() =>
                {
                    try { rainQ.Enqueue((Weather.FetchRain(), null)); }
                    catch (Exception e) { rainQ.Enqueue((null, e)); }
                }) { IsBackground = true }.Start();
            }
            if (!rainQ.TryDequeue(out var r)) return;
            rainBusy = false;
            if (r.err != null)
                rainCheckAt = now + 120;  // 실패하면 2분 뒤 다시
            else if (r.raining == true)
                umbrellaUntil = Math.Max(umbrellaUntil, now + (Cfg.RAIN_CHECK_MIN + 2) * 60);
        }

        void UpdateWeather(double now)
        {
            UpdateRain(now);
            if (Crossed(30))
            {
                var t = DateTime.Now;
                string today = T.Iso(t);
                if (t.Hour == Cfg.WEATHER_SAY_HOUR && weatherSaid != today && now >= weatherRetryAt && !IsDayOff(t.Date))
                    FetchWeather(true);
            }
            if (!weatherQ.TryDequeue(out var w)) return;
            weatherBusy = false;
            if (w.err != null)
            {
                if (w.scheduled) weatherRetryAt = now + 300;  // 5분 뒤 다시 시도
                else Say("날씨를 받아오지 못했어요.\n인터넷 연결을 확인해 주세요.", 4);
                return;
            }
            var (msg, rain) = w.result.Value;
            if (w.scheduled)
            {
                weatherSaid = T.TodayIso();
                SavePet();
            }
            Say(msg, 12);
            if (rain) umbrellaUntil = now + Cfg.UMBRELLA_MIN * 60;
            if (state is "idle" or "walk" or "sleep") SetState("idle", 3);  // 자고 있었으면 깨서 말함
        }

        // ---------- 매일 정해진 시간의 신나는 포즈 (점심·퇴근) ----------
        /// 지금이 DAILY_CHEERS 시간대면 (말, 끝나는 시각), 아니면 null
        static (string text, double end)? CurrentCheer()
        {
            var now = DateTime.Now;
            string hm = T.Hm(now);
            foreach (var (start, end, text) in Cfg.DAILY_CHEERS)
            {
                if (string.CompareOrdinal(start, hm) <= 0 && string.CompareOrdinal(hm, end) < 0)
                {
                    var parts = end.Split(':');
                    return (text, T.ToUnix(now.Date.AddHours(int.Parse(parts[0])).AddMinutes(int.Parse(parts[1]))));
                }
            }
            return null;
        }

        void UpdateCheer(double now)
        {
            if (!Crossed(15)) return;
            var cheer = CurrentCheer();
            if (cheer == null)
            {
                if (cheering != null)
                {
                    if (state == "happy") SetState("idle", 2);  // 시간이 끝나면 평소처럼
                    if (bubbleUntil > 0 && blabel.Text == cheering) HideBubble();
                }
                cheering = null;
                return;
            }
            var (text, end) = cheer.Value;
            if (pomoPhase == "focus") return;  // 재우기 중에는 깨우지 않음
            cheering = text;
            if (state is "idle" or "walk" or "sleep" or "home" or "happy" or "land" && TargetItem() == null)
                SetState("happy", 2);  // 계속 연장해서 시간대 내내 신나는 포즈 (열매·공이 있으면 그쪽 먼저)
            if (bubbleUntil == 0)  // 다른 말풍선이 없을 때만 (메일 알림 등이 끝나면 다시 띄움)
                Say(text, Math.Max(1, end - now));
        }

        // ---------- Claude Code 연동 ----------
        /// claude_status.json 이 바뀌었으면 읽어서: 작업 중이면 고민하는 모습, 끝나거나 확인을 기다리면 알림
        void UpdateClaude(double now)
        {
            if (now - lastClaudeCheck < Cfg.CLAUDE_CHECK_SEC) return;
            lastClaudeCheck = now;
            DateTime mtime;
            try
            {
                if (!File.Exists(Cfg.CLAUDE_STATUS))
                {
                    claudeBusy = false;
                    return;
                }
                mtime = File.GetLastWriteTimeUtc(Cfg.CLAUDE_STATUS);
            }
            catch (Exception)
            {
                claudeBusy = false;
                return;
            }
            if (mtime == claudeMtime) return;
            claudeMtime = mtime;
            var st = J.ReadFile(Cfg.CLAUDE_STATUS);
            if (st == null)
            {
                claudeMtime = null;  // 훅이 쓰는 중이면 다음에 다시
                return;
            }
            bool busy = (J.Obj(st, "sessions") ?? new()).Any(kv => J.Str(kv.Value, "state") == "working"
                                                                  && now - J.Num(kv.Value, "t", 0) < Cfg.CLAUDE_STALE_SEC);
            if (busy && !claudeBusy && state == "sleep")
                SetState("idle", R.U(3, 6));  // 졸다가도 깨서 같이 고민
            claudeBusy = busy;
            var nw = J.Arr(st, "events").Where(e => J.Num(e, "t", 0) > claudeSeenT).ToList();
            if (nw.Count == 0) return;
            claudeSeenT = nw.Max(e => J.Num(e, "t", 0));
            var last = nw[^1];
            string where = Path.GetFileName((J.Str(last, "cwd") ?? "").TrimEnd('\\', '/'));
            where = where.Length > 0 ? $"\n({where})" : "";
            string hint = "\n(누르면 Claude 창을 띄워요)";
            double secs;
            if (J.Str(last, "kind") == "waiting")
            {
                secs = 12;
                Say($"클로드가 확인을 기다려요!{where}{hint}", secs);
            }
            else
            {
                secs = 10;
                int done = nw.Count(e => J.Str(e, "kind") == "done");
                string more = done > 1 ? $" ({done}개)" : "";
                Say($"클로드 작업이 끝났어요!{more}{where}{hint}", secs);
                if (state is "idle" or "walk" or "sleep" or "home" or "land" && pomoPhase != "focus")
                    SetState("happy", 1.5);
            }
            claudeNoticeUntil = now + secs;  // 이 동안 말풍선이나 나몰빼미를 누르면 Claude 창
        }

        // ---------- 재우기(뽀모도로) 타이머 ----------
        void CheckTimers(double now)
        {
            if (pomoPhase != null && now >= pomoEnd)
            {
                if (pomoPhase == "focus")
                {
                    string today = T.TodayIso();
                    if (pomoDay != today)
                    {
                        pomoDay = today;
                        pomoCount = 0;
                    }
                    pomoCount++;
                    Gain(0, 10, 2);
                    pomoPhase = "break";
                    pomoEnd = now + Cfg.BREAK_MIN * Cfg.UNIT;
                    Say($"푹 잤다! {Cfg.FOCUS_MIN}분 집중 끝 ({pomoCount}번째)\n{Cfg.BREAK_MIN}분 쉬어요. 기지개 한번 켜볼까요?", 10);
                    // 볼에서 나오는 건 UpdateBall 이 함 (재우기가 끝났으니 볼 안에 있을 이유가 없어짐)
                }
                else
                {
                    pomoPhase = null;
                    Say("쉬는 시간 끝!\n또 집중하려면 우클릭 → 재우기", 10);
                }
            }
            CheckActivity(now);
        }

        /// 똑똑한 휴식 알림: 쉬지 않고 WORK_STRETCH_MIN 분 넘게 마우스·키보드를 썼을 때만 스트레칭 알림.
        /// 입력이 BREAK_RESET_MIN 분 없으면 쉰 것으로 보고 처음부터 다시 셈
        void CheckActivity(double now)
        {
            if (now - lastActivityCheck < 5) return;
            lastActivityCheck = now;
            if (Win32.IdleSeconds() >= Cfg.BREAK_RESET_MIN * 60)
                activeSince = null;
            else if (activeSince == null)
                activeSince = now;
            else if (stretchVar.Get() && pomoPhase != "focus" && now - activeSince.Value >= Cfg.WORK_STRETCH_MIN * 60)
            {
                activeSince = now;  // 알린 뒤 다시 셈
                Say($"{Cfg.WORK_STRETCH_MIN}분 넘게 쉬지 않고 일했어요.\n잠깐 일어나서 어깨 돌리고 물 한 잔 마셔요.", 10);
                if (state is "idle" or "walk" or "sleep" or "home") SetState("happy", 1.2);
            }
        }

        /// 출근 인사: MORNING_UNTIL 시 전에 그날 처음 자리에 앉으면 오늘 일정·할 일을 한 번 알려 줌
        void CheckMorning(double now)
        {
            if (now - lastMorningCheck < 5) return;
            lastMorningCheck = now;
            var t = DateTime.Now;
            string today = T.Iso(t);
            if (greetDay == today || t.Hour >= Cfg.MORNING_UNTIL || !HasScheduleSource
                || brief != null || Win32.IdleSeconds() > 30)  // 브리핑 알림이 떠 있으면 그걸 가리지 않게 나중에
                return;
            greetDay = today;
            SavePet();
            GcalRun("morning", () => GatherToday());
        }

        void PomoStart()
        {
            pomoPhase = "focus";
            pomoEnd = T.Now() + Cfg.FOCUS_MIN * Cfg.UNIT;
            Say("전 좀 잘게요", 4);  // 몬스터볼로 가는 건 UpdateBall 이 함
        }

        void PomoStop()
        {
            pomoPhase = null;
            Say("음... 깼어요!", 3);
        }
    }
}

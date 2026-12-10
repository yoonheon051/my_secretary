// Pet 본체: 창과 수치를 만들고 (생성자), 기능별 조각(같은 폴더의 다른 파일들, partial class)을 합침
// Python 판 mascot/pet/core.py 를 옮긴 것. 파일 이름도 Python 판 조각 이름을 따름
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace MySecretary
{
    public partial class Pet
    {
        public readonly double S;
        readonly OverlayWindow root;      // 나몰빼미 창
        Painter canvas;

        Dictionary<string, SpeciesDef> speciesDefs;
        string speciesId;
        SpeciesDef species;
        Dictionary<string, JsonObject> pets = new();  // 포켓몬마다 따로 저장하는 {id: {full, mood, affection, ball}}

        double x, y, vx, vy;
        int dir;
        double bob;
        int winBob;    // bob 을 창 위치로 옮긴 양(px)
        int frame;
        double blinkUntil;
        bool dizzy, thrown, greeted;
        IntPtr surface = IntPtr.Zero;      // 서 있는 창 (0 이면 화면 바닥)
        double surfLeft;
        IntPtr leftSurface = IntPtr.Zero;  // 일부러 뛰어내린 창 (바닥에 닿을 때까지 그 창엔 착지 안 함)
        bool leapOk;
        List<Platform> platforms = new();
        (double x, double y)? flyPlat;
        double flyTarget;
        readonly BoolVar perchVar = new(true);
        readonly BoolVar roamVar = new(false);    // 참이면 집 없이 화면 전체를 돌아다님
        readonly BoolVar wanderVar = new(false);  // 참이면 집 모드에서도 가끔 다른 모니터로 놀러 감
        class Visit { public IntPtr Surface; public double Dx; public double Until; }
        Visit visit;  // 잠깐 놀러 간 곳. null 이면 바닥의 몬스터볼 집
        bool menuOpen;
        bool hidden;   // Ctrl+Alt+H 로 화면에서 치워 둔 상태
        Window dialog; // 열려 있는 설정 창
        // 몬스터볼: 재우기·퇴근 종료 예고 때 나몰빼미가 들어가 있는 곳
        bool inBall;
        class Fx { public string Kind; public double T0; }
        Fx ballFx;
        string ballSig;
        double ballHoldUntil, ballClickUntil, capT0, relT0, travel;
        bool travelRoom, ballFront;
        double sinkT;
        int sinkNow;          // 볼 위에 서 있을 때 나몰빼미 창을 올리는 양(px, 음수가 위)
        string ballRoute;     // 볼을 누른 동작이 가는 곳
        bool dragging;
        string state = "flutter";
        double until;

        string pomoPhase;     // null / "focus" / "break"
        double pomoEnd;
        int pomoCount;
        string pomoDay;

        (List<CalEvent> events, List<Todo> todos)? todayData;  // 상태 카드용 오늘 (일정, 할 일)
        double todayAt;
        readonly BoolVar stretchVar = new(true);
        double? activeSince;  // 쉬지 않고 계속 입력하기 시작한 시각
        double lastActivityCheck, lastMorningCheck;
        readonly HotkeyListener hotkeys = new();

        public readonly List<Item> Items = new();
        double heartUntil;
        HashSet<string> offDays = new();  // 쉬는 날 (공휴일 + 내 휴가)
        BoolVar briefAutoVar, briefAppVar, shutdownVar;
        double? shutdownAt;    // 종료 예고 중이면 실제로 끌 시각
        double shutdownWarned;
        string shutdownDone;   // 종료 명령을 보낸 날짜 (그날은 다시 안 함)
        double lastShutdownCheck;
        readonly ConcurrentQueue<((string msg, bool rain)? result, Exception err, bool scheduled)> weatherQ = new();
        bool weatherBusy;
        double weatherRetryAt;
        readonly ConcurrentQueue<(bool? raining, Exception err)> rainQ = new();
        bool rainBusy;
        double rainCheckAt, umbrellaUntil;
        string cheering;
        string lastSig;
        (int, int)? lastPos;
        double lastTick, lastSave, lastWhine, lastFrameT;
        int step = 1;
        double k = 1.0;
        double lastAreaCheck, lastRestack, lastPlatforms;
        bool claudeBusy;
        DateTime? claudeMtime;
        double claudeSeenT;
        double lastClaudeCheck, claudeNoticeUntil;
        double lastHolidayFetch;
        bool? wasDayOff;
        readonly GoogleCalendar gcal = new();
        readonly NotionClient notion = new();
        readonly ConcurrentQueue<(string kind, object result, Exception err)> gcalQ = new();
        readonly Dictionary<string, HashSet<string>> vacSources = new();
        double lastNotionSync;
        string reportChecked, reportClosed, reportUrl;
        double lastGcalSync;
        bool syncAnnounce;
        string agendaDate;

        readonly ConcurrentQueue<(string kind, object data)> mailQ = new();
        MailChecker mail;
        HashSet<string> mailKnown;
        List<(string who, string subject)> mailRecent = new();
        bool hasLetter;
        Brief brief;          // 아직 안 연 오전 브리핑. 있으면 신문을 물고 있음
        double briefSince, letterClickUntil;

        readonly ConcurrentQueue<(string kind, object data)> slackQ = new();
        SlackChecker slack;
        string slackErr;
        double slackNoticeUntil;
        string slackOpenTo;
        bool slackAnnounce;

        readonly EventWaitHandle wakeEvent;

        public Pet()
        {
            S = Win32.SystemScale();
            root = new OverlayWindow(S);
            speciesDefs = Species.Defs();
            speciesId = Species.PeekSpeciesId(speciesDefs);
            species = speciesDefs[speciesId];
            LoadCharacter();
            canvas = new Painter(S);
            canvas.SetSizePx(W, H);
            root.Content = canvas;
            root.SizePx(W, H);

            UpdateArea();
            x = R.U(homeArea.L, homeArea.R - W);  // 주 모니터 위쪽에서 나타남
            y = homeArea.T;
            dir = R.Sign();
            BuildHome();
            SetState("flutter");  // 화면 위에서 나타나 집까지 날아옴

            hotkeys.Start();
            LoadHolidayCache();
            LoadPet();  // 꺼 둔 동안 줄어드는 양을 계산할 때 휴일 목록이 필요해서 그다음에
            briefAutoVar = new BoolVar(briefAutoSaved);
            briefAppVar = new BoolVar(briefAppSaved);  // 브리핑을 전용 창으로 열기
            shutdownVar = new BoolVar(shutdownSaved);  // 18:30 이후 자동 종료
            double now = T.Now();
            lastTick = lastSave = lastWhine = lastFrameT = now;
            claudeSeenT = now;  // 이 시각 이후의 이벤트만 알림 (켜기 전 일은 조용히)

            BuildBubble();

            var cfg = Secrets.LoadMailCfg();
            if (cfg != null) StartMail(cfg.Value.addr, cfg.Value.password);
            var tok = Secrets.LoadSecret(Cfg.SLACK_TOKEN);
            if (!string.IsNullOrEmpty(J.Str(tok, "token"))) StartSlack(J.Str(tok, "token"));

            canvas.MouseLeftButtonDown += (s, e) => { canvas.CaptureMouse(); OnPress(); };
            canvas.MouseMove += (s, e) => { if (canvas.IsMouseCaptured) OnMotion(); };
            canvas.MouseLeftButtonUp += (s, e) => { canvas.ReleaseMouseCapture(); OnRelease(); };
            canvas.MouseRightButtonUp += (s, e) => OnMenu();

            root.MovePx((int)x, (int)y);
            root.ShowNA();
            root.MovePx((int)x, (int)y);

            // 누가 나몰빼미를 또 켜려고 하면 받는 신호 (SingleInstance). 자동으로 다시 꺼지는 이벤트
            wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, SingleInstance.WAKE_EVENT);
            Tick();
            After(4000, CheckHotkeys);
            After(1000, CheckWake);
        }

        /// tkinter 의 root.after(ms, fn)
        static void After(int ms, Action a)
        {
            var t = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(Math.Max(1, ms)) };
            t.Tick += (s, e) =>
            {
                t.Stop();
                a();
            };
            t.Start();
        }

        /// 누가 또 켜려고 했으면 '이미 켜져 있어요' 하고 인사
        void CheckWake()
        {
            try
            {
                if (wakeEvent.WaitOne(0))
                {
                    Say("저 여기 있어요!\n(이미 켜져 있어요)", 5);
                    if (state is "idle" or "walk" or "sleep" or "home" or "land")
                        SetState("happy", 1.5);
                }
            }
            finally
            {
                After(1000, CheckWake);
            }
        }

        /// 다른 프로그램이 이미 쓰는 단축키라 등록하지 못했으면 알려 줌
        void CheckHotkeys()
        {
            List<string> failed;
            lock (hotkeys.Failed) failed = new List<string>(hotkeys.Failed);
            if (failed.Count > 0)
                Say($"단축키 {string.Join(", ", failed)} 는\n다른 프로그램이 쓰고 있어서 못 썼어요.\n상태 카드 메뉴에서 써 주세요.", 8);
        }
    }
}

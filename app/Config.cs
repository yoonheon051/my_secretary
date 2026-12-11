// 설정 상수: 타이머·화면 갱신·파일 경로·알림 간격·색·말 모음 (여기 숫자만 고치면 동작이 바뀜)
// Python 판 mascot/constants.py 를 옮긴 것
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace MySecretary
{
    public static class Cfg
    {
        public const double UNIT = 60;  // 타이머의 1분 (초)
        public const int FOCUS_MIN = 25;
        public const int BREAK_MIN = 5;
        public const int WORK_STRETCH_MIN = 90;  // 이만큼 쉬지 않고 계속 일하면 스트레칭 알림
        public const int BREAK_RESET_MIN = 5;    // 마우스·키보드 입력이 이만큼 없으면 쉰 것으로 보고 다시 셈
        public const int MORNING_UNTIL = 13;     // 이 시각(시) 전에 그날 처음 자리에 앉으면 출근 인사 + 오늘 할 일
        public const string CLAUDE_NEW_CHAT = "https://claude.ai/new?q=";  // 클로드에게 묻기: 새 대화에 질문을 채워서 엶
        // 어디서든 누르는 단축키 (Ctrl+Alt+글자): 할 일 빠른 추가, 클로드에게 묻기, 숨기기, 일일 업무
        public static readonly (int id, char key, string name)[] HOTKEYS =
        {
            (1, 'N', "quick_todo"), (2, 'K', "ask_claude"), (3, 'H', "toggle_hidden"), (4, 'D', "daily_report"),
        };
        public const int TICK_MS = 33;        // 날거나 떨어질 때 화면 갱신 간격 (약 30번/초). 속도 값들은 이 간격 기준
        public const int WALK_TICK_MS = 50;   // 걸을 때 (약 20번/초, 한 번에 그만큼 더 걸어서 속도는 같음)
        public const int CALM_TICK_MS = 150;  // 가만히 서 있거나 잘 때 (CPU 절약)

        // 프로젝트 폴더: characters·data·settings_local.py 가 있는 곳.
        // exe 가 있는 폴더부터 위로 올라가며 찾음 (--root <폴더> 로 직접 정할 수도 있음)
        public static readonly string HERE = FindRoot();
        public static readonly string DATA_DIR = Path.Combine(HERE, "data");
        public static readonly string ROWLET_DIR = Path.Combine(HERE, "characters", "rowlet");
        static readonly string[] _DATA_FILES = { "save.json", "holidays.json", "error.log", "client_secret.json", "slack_manifest.yaml",
            "calendar_token.dat", "notion_client.dat", "notion_token.dat", "mail.dat", "slack_token.dat" };
        static readonly string[] _ROWLET_FILES = { "character.png", "character.json", "character_sleep.png", "character_hungry.png",
            "character_grumpy.png" };

        static string FindRoot()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "--root")
                    return Path.GetFullPath(args[i + 1]);
            string exeDir = AppContext.BaseDirectory.TrimEnd('\\', '/');
            var d = new DirectoryInfo(exeDir);
            for (int i = 0; i < 6 && d != null; i++, d = d.Parent)
            {
                if (Directory.Exists(Path.Combine(d.FullName, "characters"))
                    || File.Exists(Path.Combine(d.FullName, "settings_local.py"))
                    || Directory.Exists(Path.Combine(d.FullName, "data")))
                    return d.FullName;
            }
            return exeDir;
        }

        /// 예전처럼 프로젝트 폴더 바로 아래에 있던 파일을 새 자리로 옮김 (새 자리에 이미 있으면 그대로 둠)
        public static void MoveOldFiles()
        {
            foreach (var (folder, names) in new[] { (DATA_DIR, _DATA_FILES), (ROWLET_DIR, _ROWLET_FILES) })
            {
                foreach (var name in names)
                {
                    string old = Path.Combine(HERE, name), nw = Path.Combine(folder, name);
                    if (File.Exists(old) && !File.Exists(nw))
                    {
                        try
                        {
                            Directory.CreateDirectory(folder);
                            File.Move(old, nw);
                        }
                        catch (Exception) { }
                    }
                }
            }
            try { Directory.CreateDirectory(DATA_DIR); } catch (Exception) { }
        }

        /// 기본 캐릭터(나몰빼미) 그림 파일 경로
        public static string Resource(string name) => Path.Combine(ROWLET_DIR, name);

        /// 개인 데이터 파일 경로 (data 폴더)
        public static string DataFile(string name) => Path.Combine(DATA_DIR, name);

        // ---------- 개인 설정 settings_local.py (GitHub 에 안 올라감). 없으면 settings_local.example.py 의 빈 기본값 ----------
        // Python 파일이지만 'NAME = 값' 줄만 읽으면 되므로 직접 읽음 (문자열·숫자만)
        static readonly Dictionary<string, string> _LOCAL = LoadLocal();

        static Dictionary<string, string> LoadLocal()
        {
            foreach (var name in new[] { "settings_local.py", "settings_local.example.py" })
            {
                string path = Path.Combine(HERE, name);
                if (File.Exists(path))
                    return ParseLocal(File.ReadAllLines(path));
            }
            return new Dictionary<string, string>();
        }

        /// 'NAME = "값"' / 'NAME = 값  # 설명' 줄들 → 이름별 값 (주석·빈 줄·그 밖의 줄은 건너뜀)
        internal static Dictionary<string, string> ParseLocal(IEnumerable<string> lines)
        {
            // 정규식은 여기서 만듦: 정적 필드로 두면 _LOCAL 초기화 때 아직 null 일 수 있음
            var re = new Regex(@"^\s*([A-Za-z_]\w*)\s*=\s*(?:""((?:[^""\\]|\\.)*)""|'((?:[^'\\]|\\.)*)'|([^#\s]+))");
            var d = new Dictionary<string, string>();
            foreach (var line in lines)
            {
                var m = re.Match(line);
                if (!m.Success)
                    continue;
                string v = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value;
                d[m.Groups[1].Value] = Regex.Unescape(v);
            }
            return d;
        }

        public static string LocalSetting(string key, string def = "") => _LOCAL.TryGetValue(key, out var v) ? v : def;

        public static double LocalNumber(string key, double def)
            => _LOCAL.TryGetValue(key, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : def;

        public static readonly string CHAR_PNG = Resource("character.png");
        public static readonly string CHAR_JSON = Resource("character.json");
        public static readonly string SAVE_JSON = DataFile("save.json");

        // 다마고치 수치 (0~100). 1분마다 줄어드는 양: 배부름은 약 10시간, 기분은 약 8시간이면 바닥
        public const double FULL_DECAY = 100.0 / 600;
        public const double MOOD_DECAY = 100.0 / 480;
        public const int WHINE_MIN = 10;  // 배고프거나 심심할 때 조르는 간격(분)
        public const double HUNGRY_AT = 30;  // 배부름이 이 값 이하면 배고픈 모습
        public const double GRUMPY_AT = 30;  // 기분이 이 값 이하면 뾰로통한 모습 (둘 다면 배고픈 모습이 먼저)
        // 모습별 그림 속 부리 위치(그림 크기에 대한 비율, 왼쪽을 볼 때)와 발을 따로 그려야 하는지
        public static readonly Dictionary<string, (double bx, double by, bool feet)> POSE_INFO = new()
        {
            ["hungry"] = (0.47, 0.55, true),
            ["grumpy"] = (0.33, 0.48, false),
        };

        public const double HOME_RANGE = 120;  // 놀러 간 곳에서 좌우로 돌아다니는 거리(px)
        public static readonly (double, double) VISIT_MOVED = (20, 40);   // 옮겨 놓았을 때 그 주변에 머무는 시간(초)
        public static readonly (double, double) VISIT_PLAYED = (10, 20);  // 바닥에 떨어진 열매를 먹은 뒤 머무는 시간(초)
        public static readonly (double, double) VISIT_OTHER = (60, 150);  // 다른 모니터로 놀러 갔을 때 머무는 시간(초)
        public const double WANDER_CHANCE = 0.02;  // 집에서 다음 행동을 고를 때 다른 모니터로 놀러 갈 확률

        // 휴일에는 배부름·기분이 줄지 않음 (주말 + Google 공휴일 캘린더 + 내 휴가 일정)
        public const string HOLIDAY_ICS = "https://calendar.google.com/calendar/ical/"
                                          + "ko.south_korea%23holiday%40group.v.calendar.google.com/public/basic.ics";
        public static readonly string HOLIDAY_CACHE = DataFile("holidays.json");  // 인터넷이 안 될 때를 위해 받아 둔 휴일 목록
        public const double HOLIDAY_REFRESH_SEC = 6 * 3600;
        public const string VACATION_MARK = "NAMOL-연차:";  // 오전 브리핑 알림 메일 본문에서 내 연차 날짜가 적힌 줄의 시작

        // 퇴근길 날씨 (Open-Meteo, 키 필요 없음): 평일 오후 6시에 6~7시 예보를 알려 줌
        public static readonly string WEATHER_PLACE = LocalSetting("WEATHER_PLACE", "서울");
        public static readonly double WEATHER_LAT = LocalNumber("WEATHER_LAT", 37.5665);
        public static readonly double WEATHER_LON = LocalNumber("WEATHER_LON", 126.9780);
        static string Num(double v) => v.ToString(CultureInfo.InvariantCulture);
        public static readonly string WEATHER_URL =
            $"https://api.open-meteo.com/v1/forecast?latitude={Num(WEATHER_LAT)}&longitude={Num(WEATHER_LON)}"
            + "&hourly=temperature_2m,apparent_temperature,weather_code,precipitation_probability"
            + "&timezone=Asia%2FSeoul&forecast_days=1";
        public static readonly int[] WEATHER_HOURS = { 18, 19 };  // 퇴근길로 볼 시간대
        public const int WEATHER_SAY_HOUR = 18;  // 이 시각(시)에 말함
        public const int UMBRELLA_MIN = 30;      // 비 예보면 우산을 들고 있는 시간(분)
        public static readonly string RAIN_URL =
            $"https://api.open-meteo.com/v1/forecast?latitude={Num(WEATHER_LAT)}&longitude={Num(WEATHER_LON)}"
            + "&current=precipitation,weather_code&timezone=Asia%2FSeoul";
        public const int RAIN_CHECK_MIN = 10;  // 지금 비가 오는지 확인하는 간격(분)

        // 매일 이 시간 동안 신나는 포즈를 하면서 말풍선을 띄움 (시작, 끝(포함 안 함), 말)
        public static readonly (string start, string end, string text)[] DAILY_CHEERS =
        {
            ("12:25", "12:35", "점심시간이다!"),
            ("18:25", "18:35", "퇴근시간이다!"),
        };

        // Google Calendar API (OAuth)
        public static readonly string GCAL_CLIENT = DataFile("client_secret.json");
        public static readonly string GCAL_TOKEN = DataFile("calendar_token.dat");
        public const string GCAL_SCOPE = "https://www.googleapis.com/auth/calendar.events";
        public const string GCAL_EVENTS = "https://www.googleapis.com/calendar/v3/calendars/primary/events";
        public const double GCAL_SYNC_SEC = 6 * 3600;

        // Notion API (OAuth 공개 통합)
        public static readonly string NOTION_CLIENT = DataFile("notion_client.dat");
        public static readonly string NOTION_TOKEN = DataFile("notion_token.dat");
        public const int NOTION_PORT = 8742;
        public static readonly string NOTION_REDIRECT = $"http://localhost:{NOTION_PORT}/notion";
        public const string NOTION_API = "https://api.notion.com/v1";
        public const string NOTION_VERSION = "2022-06-28";
        public static readonly string NOTION_EMAIL = LocalSetting("NOTION_EMAIL");
        public static readonly string NOTION_TODO_DB = LocalSetting("NOTION_TODO_DB");
        public static readonly string NOTION_CAL_DB = LocalSetting("NOTION_CAL_DB");
        public static readonly string NOTION_PAGE_NAME = LocalSetting("NOTION_PAGE_NAME", "일정·할 일 데이터베이스가 있는 페이지");
        public static readonly string[] NOTION_TODO_CATEGORIES = { "시설/장비", "구매", "네트워크", "행정", "기타" };
        public const int REPORT_CHECK_HOUR = 18;
        // 퇴근 후 자동 종료
        public const string SHUTDOWN_AFTER = "18:30";
        public static readonly (int h, int m) REPORT_CLOSE_AT = (18, 30);
        public const int SHUTDOWN_IDLE_MIN = 10;
        public const int SHUTDOWN_WARN_SEC = 180;

        // Claude Code 연동: 훅(--claude-hook)이 이 파일에 작업 상태를 적음
        public static readonly string CLAUDE_STATUS = Path.Combine(
            Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "my_secretary", "claude_status.json");
        public const double CLAUDE_CHECK_SEC = 0.5;
        public const double CLAUDE_STALE_SEC = 6 * 3600;

        public static readonly string MAIL_CFG = DataFile("mail.dat");
        public const int MAIL_POLL_SEC = 60;
        public const string GMAIL_URL = "https://mail.google.com/mail/u/0/#inbox";
        public const string APP_PASSWORD_URL = "https://myaccount.google.com/apppasswords";

        // character.json 에 색이 없을 때 쓰는 기본색
        public const string BROWN = "#c0915f";
        public const string CREAM = "#f7f1e3";
        public const string EYE = "#2a1f17";
        public const string LEAF = "#58b84f";
        public const string FOOT = "#e98a33";
        public const string FOOT_D = "#b5641f";

        public static readonly string[] LINES =
        {
            "오늘도 화이팅이에요.",
            "물 한 잔 마시고 올까요?",
            "잠깐 먼 곳을 보면서 눈 좀 쉬어요.",
            "나뭇잎 나비넥타이, 멋지죠?",
            "고개를 거의 한 바퀴 돌릴 수 있어요.",
            "어깨 힘 빼요. 후~",
        };

        // ---------- Slack 알림 ----------
        public static readonly string SLACK_TOKEN = DataFile("slack_token.dat");
        public static readonly string SLACK_MANIFEST = DataFile("slack_manifest.yaml");
        public const int SLACK_POLL_SEC = 60;
        public const int SLACK_DM_ACTIVE_DAYS = 14;
        public const double SLACK_DM_REFRESH_SEC = 1800;
    }
}

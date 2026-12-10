// 마우스 입력·메뉴 (Python 판 pet/input_events.py)
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace MySecretary
{
    public partial class Pet
    {
        (int x, int y) press;
        (double x, double y) grabOff;
        List<(double t, double x, double y)> trail = new();

        // ---------- 입력 ----------
        void OnPress()
        {
            press = Win32.Cursor();
            grabOff = (press.x - x, press.y - y);
            trail = new() { (T.Now(), x, y) };
            dragging = false;
        }

        void OnMotion()
        {
            var (ex, ey) = Win32.Cursor();
            if (!dragging)
            {
                if (Math.Abs(ex - press.x) + Math.Abs(ey - press.y) < 5) return;
                dragging = true;
                SetState("drag");
                Say("앗?!", 1.2);
            }
            x = ex - grabOff.x;
            y = ey - grabOff.y;
            double now = T.Now();
            trail.Add((now, x, y));
            var keep = trail.FindAll(p => now - p.t < 0.1);
            trail = keep.Count > 0 ? keep : new() { trail[^1] };
        }

        void OnRelease()
        {
            if (!dragging)
            {
                OnClick();
                return;
            }
            dragging = false;
            var (t0, x0, y0) = trail[0];
            var (t1, x1, y1) = trail[^1];
            double dt = Math.Max(t1 - t0, 0.016);
            double lim = 40 * S;
            vx = Math.Max(-lim, Math.Min(lim, (x1 - x0) / dt * Cfg.TICK_MS / 1000));
            vy = Math.Max(-lim, Math.Min(lim, (y1 - y0) / dt * Cfg.TICK_MS / 1000));
            thrown = true;
            SetState("hover");  // 툭 떨어지지 않고 날개를 파닥이며 내려앉음
        }

        void OnClick()
        {
            if (T.Now() < claudeNoticeUntil)  // Claude 알림이 떠 있으면 Claude 창 띄우기
                OpenClaude();
            else if (T.Now() < slackNoticeUntil)  // Slack 알림이 떠 있으면 Slack 열기
                OpenSlack();
            else if (brief != null)
                BriefClick();
            else if (reportUrl != null)  // 일일 업무 알림 뒤: Notion 일일보고 열기
            {
                Win32.OpenUrl(reportUrl);
                reportUrl = null;
                Say("일일 업무를 열었어요! 오늘도 수고했어요.", 4);
            }
            else if (hasLetter)
                LetterClick();
            else if (pomoPhase == "focus")
            {
                double left = Math.Max(0, (int)(pomoEnd - T.Now()));
                int amount = Math.Max(1, (int)Math.Ceiling(left / 60));  // 1분 안 남았어도 '1분'으로
                Say($"쿨쿨... {amount}분 뒤에 일어날게요.", 3);
            }
            else if (state == "sleep")
            {
                SetState("idle", 2);
                if (HasScheduleSource && agendaDate != T.TodayIso())
                    ShowAgenda();  // 그날 첫 클릭이면 깨면서 오늘 일정부터
                else
                    Say("음... 깼어요!", 2);
            }
            else if (HasScheduleSource && agendaDate != T.TodayIso())
                ShowAgenda();  // 그날 처음 클릭하면 오늘 일정부터
            else
            {
                // 쓰다듬기
                if (Gain(0, 4, 0.5)) return;
                if (full < 30)
                    Say("쓰다듬어 줘서 좋은데... 배고파요.", 3);
                else if (mood > 70 && R.Next() < 0.5)
                {
                    Say(R.Choice(new[] { "헤헤, 좋아요!", "기분 좋아요~♥", "더 쓰다듬어 주세요!" }), 2);
                    if (state is "idle" or "walk" or "sleep" or "home")
                        SetState("happy", 1.2);  // 기분 좋으면 신나는 포즈
                }
                else
                    Say(R.Choice(Cfg.LINES), 3);
            }
        }

        /// 우클릭: 상태 카드를 열고 닫음. 나머지 메뉴는 카드의 '일정·업무', '설정·기타' 버튼에서
        void OnMenu() => ShowStatus();

        /// 상태 카드 '일정·업무' 버튼: 일정·할 일, 브리핑, 날씨, 할 일 빠른 추가, 클로드에게 묻기
        ContextMenu ScheduleMenu()
        {
            var m = Ui.Menu();
            if (HasScheduleSource)
            {
                Ui.Cmd(m, "오늘 일정 보기", ShowAgenda);
                Ui.Cmd(m, "내 일정 (Google·Notion 팀 일정)...", ScheduleWindow);
            }
            if (notion.Connected)
                Ui.Cmd(m, "내 할 일 (Notion TODO)...", TodoWindow);
            Ui.Cmd(m, "오전 브리핑 다시 열기", ReopenBrief);
            Ui.Cmd(m, $"퇴근길 날씨 지금 보기 ({Cfg.WEATHER_PLACE})", () => FetchWeather());
            Ui.SepItem(m);
            if (notion.Connected)
            {
                Ui.Cmd(m, "할 일 빠르게 추가  (Ctrl+Alt+N)", QuickTodo);
                Ui.Cmd(m, "일일 업무 쓰기  (Ctrl+Alt+D)", DailyReport);
            }
            Ui.Cmd(m, "클로드에게 묻기  (Ctrl+Alt+K)", AskClaude);
            Ui.Cmd(m, "숨기기·보이기  (Ctrl+Alt+H)", ToggleHidden);
            return m;
        }

        /// 상태 카드 '설정·기타' 버튼: 설정(하위 메뉴), 날아다니기, 집으로 돌아가기, 종료
        ContextMenu MoreMenu()
        {
            var m = Ui.Menu();
            var s = Ui.Sub(m, "설정");
            Ui.CheckCmd(s, "자유롭게 돌아다니기 (끄면 집 근처에서만)", roamVar);
            if (monitors.Count > 1)
                Ui.CheckCmd(s, "가끔 다른 모니터로 놀러 가기", wanderVar);
            Ui.CheckCmd(s, "열린 창 위에 올라가기", perchVar);
            Ui.CheckCmd(s, $"{Cfg.WORK_STRETCH_MIN}분 넘게 쉬지 않으면 스트레칭 알림", stretchVar);
            Ui.CheckCmd(s, $"{Cfg.SHUTDOWN_AFTER} 이후 자리를 비우면 PC 자동 종료", shutdownVar, ShutdownToggled);
            Ui.SepItem(s);
            Ui.CheckCmd(s, "오전 브리핑 자동으로 열기", briefAutoVar, SavePet);
            Ui.CheckCmd(s, "브리핑을 전용 창으로 열기 (끄면 브라우저 탭)", briefAppVar, SavePet);
            Ui.SepItem(s);
            if (gcal.Connected) Ui.Cmd(s, "Google 캘린더 연결 끊기", GcalDisconnect);
            else Ui.Cmd(s, "Google 캘린더 연결...", GcalConnect);
            if (notion.Connected) Ui.Cmd(s, "Notion 연결 끊기", NotionDisconnect);
            else Ui.Cmd(s, "Notion 연결...", NotionSetup);
            Ui.Cmd(s, "Gmail 알림 설정...", MailSetup);
            if (slack != null || File.Exists(Cfg.SLACK_TOKEN)) Ui.Cmd(s, "Slack 알림 끄기", SlackOff);
            else Ui.Cmd(s, "Slack 알림 설정...", SlackSetup);
            if (mail != null || File.Exists(Cfg.MAIL_CFG)) Ui.Cmd(s, "Gmail 알림 끄기", MailOff);
            Ui.SepItem(m);
            Ui.Cmd(m, "날아다니기", StartFly);
            if (monitors.Count > 1)
                Ui.Cmd(m, "다른 모니터로 놀러 가기", () => VisitOtherMonitor(true));
            Ui.Cmd(m, "집으로 돌아가기", FlyHome);
            Ui.SepItem(m);
            Ui.Cmd(m, "종료", Quit);
            return m;
        }

        /// 버튼 바로 아래에 메뉴를 띄움. 닫힐 때까지 앞뒤 순서를 건드리지 않음
        void PopupMenu(ContextMenu m, FrameworkElement under)
        {
            menuOpen = true;
            m.PlacementTarget = under;
            m.Placement = PlacementMode.Bottom;
            m.Closed += (s, e) =>
            {
                menuOpen = false;
                Restack();
            };
            m.IsOpen = true;
        }
    }
}

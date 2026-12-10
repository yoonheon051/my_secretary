// 퇴근 후 자동 종료·브리핑 자동 열기·편지·Gmail 설정·종료 (Python 판 pet/auto_shutdown.py)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace MySecretary
{
    public partial class Pet
    {
        // ---------- 퇴근 후 자동 종료 ----------
        /// 규칙 하나: SHUTDOWN_AFTER 이후 마우스·키보드 입력이 SHUTDOWN_IDLE_MIN 분 동안 없으면
        /// SHUTDOWN_WARN_SEC 초 예고 뒤 PC 종료. 그 사이 아무거나 건드리면 취소 (나몰빼미를 누르는 것도 입력).
        /// Claude 작업 중(또는 재우기 중)에는 조용히 기다렸다가, 끝나면 다시 같은 규칙으로
        void UpdateShutdown(double now)
        {
            if (now - lastShutdownCheck < 1) return;
            lastShutdownCheck = now;
            var after = TimeSpan.ParseExact(Cfg.SHUTDOWN_AFTER, @"hh\:mm", CultureInfo.InvariantCulture);
            bool wait = claudeBusy || pomoPhase == "focus";
            if (!shutdownVar.Get() || DateTime.Now.TimeOfDay < after || wait || shutdownDone == T.TodayIso())
            {
                if (shutdownAt != null)
                {
                    shutdownAt = null;
                    if (wait) Say("클로드가 일하는 중이라\n끝날 때까지 기다릴게요.", 4);
                }
                return;
            }
            double idle = Win32.IdleSeconds();
            if (shutdownAt == null)
            {
                if (idle >= Cfg.SHUTDOWN_IDLE_MIN * 60)
                {
                    shutdownAt = now + Cfg.SHUTDOWN_WARN_SEC;
                    shutdownWarned = now;
                    SayShutdown(now);
                }
                return;
            }
            if (idle < now - shutdownWarned - 1)  // 예고한 뒤에 마우스·키보드를 건드림 → 자리에 있음
            {
                shutdownAt = null;
                Say("자리에 계시네요! PC는 그대로 둘게요.", 4);
                return;
            }
            if (now >= shutdownAt.Value)
            {
                shutdownAt = null;
                ShutdownPc();
            }
            else if ((int)(shutdownAt.Value - now) % 30 == 0)
                SayShutdown(now);  // 30초마다 남은 시간을 다시 알려 줌
        }

        void SayShutdown(double now)
        {
            int left = Math.Max(0, (int)Math.Round(shutdownAt.Value - now));
            string when = left >= 60 ? $"{left / 60}분 {left % 60}초" : $"{left}초";
            Say($"퇴근 시간이에요! {when} 뒤에 PC를 끌게요.\n(마우스나 키보드를 건드리면 취소돼요)", Cfg.SHUTDOWN_WARN_SEC + 5);
            if (state is "idle" or "walk" or "sleep" or "home") SetState("happy", 1.2);
        }

        void ShutdownToggled()
        {
            SavePet();
            if (!shutdownVar.Get()) shutdownAt = null;
            Say($"{Cfg.SHUTDOWN_AFTER} 이후 자동 종료를 " + (shutdownVar.Get() ? "켰어요." : "껐어요."), 3);
        }

        /// 완전 종료 (빠른 시작용 최대 절전 없이). 강제 종료(/f)는 안 써서, 저장 안 한 문서가 있으면 Windows 가 물어봄
        void ShutdownPc()
        {
            SavePet();
            shutdownDone = T.TodayIso();  // 한 번 보냈으면 (Windows 에서 취소했더라도) 오늘은 다시 안 함
            ballHoldUntil = T.Now() + 120;  // 꺼질 때까지 볼 안에 있음 (Windows 에서 취소하면 2분 뒤에 나옴)
            Say("오늘도 수고했어요!", 10);
            try
            {
                var psi = new ProcessStartInfo("shutdown") { UseShellExecute = false, CreateNoWindow = true };
                foreach (var a in new[] { "/s", "/t", "3", "/c", "퇴근 시간이라 PC를 끕니다." }) psi.ArgumentList.Add(a);
                Process.Start(psi);
            }
            catch (Exception e)
            {
                Say($"PC를 끄지 못했어요.\n{Err(e, 60)}", 6);
            }
        }

        const double BRIEF_PRESENT_SEC = 30;  // 이 시간 안에 마우스·키보드를 건드렸으면 자리에 있는 것으로 봄

        /// 자동 열기: 브리핑이 와 있고 사용자가 자리에 있으면 바로 열기
        void UpdateBrief()
        {
            if (brief != null && briefAutoVar.Get() && Crossed(10)
                && T.Now() - briefSince > 2.5  // '도착했어요' 말풍선을 잠깐 보여 준 뒤
                && Win32.IdleSeconds() < BRIEF_PRESENT_SEC)
                BriefClick();
        }

        void LetterClick()
        {
            double now = T.Now();
            if (now < letterClickUntil)
            {
                letterClickUntil = 0;
                hasLetter = false;
                Win32.OpenUrl(Cfg.GMAIL_URL);
                Say("Gmail을 열었어요!", 2);
                return;
            }
            var lines = new List<string> { $"안 읽은 메일 {mailKnown?.Count ?? 0}통" };
            foreach (var (who, subject) in mailRecent)
                lines.Add($"· {T.Cut(who, 16)}: {T.Cut(subject, 24)}");
            lines.Add("(한 번 더 클릭하면 Gmail을 열어요)");
            letterClickUntil = now + 6;
            Say(string.Join("\n", lines), 6);
        }

        void MailSetup()
        {
            var d = new DialogWindow("Gmail 알림 설정");
            dialog = d;
            var f = d.Body;
            f.Children.Add(Ui.Lbl("Gmail 계정의 '앱 비밀번호'가 필요해요. (일반 비밀번호는 안 돼요)\n"
                                 + "1. Google 계정에서 2단계 인증을 켭니다.\n"
                                 + "2. 아래 링크에서 앱 비밀번호(16자리)를 만들어 붙여넣습니다.\n"
                                 + "회사 계정은 관리자가 막아 두었을 수 있어요."));
            f.Children.Add(Ui.M(Ui.Link(Cfg.APP_PASSWORD_URL, () => Win32.OpenUrl(Cfg.APP_PASSWORD_URL)), 0, 2, 0, 10));
            var form = new Ui.Form();
            var addr = form.Add("Gmail 주소", Ui.Box(34));
            var pw = form.Add("앱 비밀번호", Ui.Pw(34));
            f.Children.Add(form.G);
            var cur = Secrets.LoadMailCfg();
            if (cur != null) addr.Text = cur.Value.addr;
            f.Children.Add(Ui.M(Ui.Note("입력한 정보는 이 PC의 내 Windows 계정에서만 풀 수 있게 암호화해서 저장해요.\n"
                                      + "메일은 읽음 처리하지 않고, 안 읽은 메일의 보낸 사람과 제목만 확인해요."), 0, 8, 0, 8));
            var warn = Ui.Warn();

            void Save()
            {
                string a = addr.Text.Trim(), p = pw.Password.Trim();
                if (a.Length == 0 || p.Length == 0) return;
                string compact = p.Replace(" ", "");
                if (!(compact.Length == 16 && compact.All(ch => ch < 128 && char.IsLetter(ch))))
                {
                    warn.Text = "앱 비밀번호는 영문 16자예요 (예: abcd efgh ijkl mnop).\n평소 쓰는 Google 비밀번호로는 로그인할 수 없어요.";
                    return;
                }
                Secrets.SaveMailCfg(a, p);
                StartMail(a, p);
                d.Close();
                Say("Gmail에 연결해 볼게요...", 3);
            }

            var btns = Ui.Row(Ui.M(Ui.Btn("저장", Save, 8), 4, 0, 4, 0), Ui.Btn("취소", d.Close, 8));
            btns.HorizontalAlignment = HorizontalAlignment.Right;
            f.Children.Add(btns);
            f.Children.Add(Ui.M(warn, 0, 6, 0, 0));
            pw.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) Save();
            };
            d.Show();
            if (cur != null) pw.Focus();
            else addr.Focus();
        }

        void Quit()
        {
            SavePet();
            StopMail();
            StopSlack();
            Application.Current.Shutdown();
        }
    }
}

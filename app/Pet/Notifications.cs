// Gmail·Slack 알림 (Python 판 pet/notifications.py)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace MySecretary
{
    public partial class Pet
    {
        // ---------- Gmail ----------
        void StartMail(string addr, string password)
        {
            StopMail();
            mailKnown = null;
            mail = new MailChecker(addr, password, mailQ);
            mail.Start();
        }

        void StopMail()
        {
            if (mail != null)
            {
                mail.StopEvt.Set();
                mail = null;
            }
            hasLetter = false;
            brief = null;
        }

        // ---------- Slack 알림 ----------
        void StartSlack(string token)
        {
            StopSlack();
            slackErr = null;
            slack = new SlackChecker(token, slackQ);
            slack.Start();
        }

        void StopSlack()
        {
            if (slack != null)
            {
                slack.StopEvt.Set();
                slack = null;
            }
        }

        void SlackOff()
        {
            StopSlack();
            try { File.Delete(Cfg.SLACK_TOKEN); } catch (Exception) { }
            Say("Slack 알림을 껐어요.\n저장된 토큰도 지웠어요.", 3);
        }

        static readonly string[] SLACK_AUTH_ERRORS = { "invalid_auth", "token_revoked", "account_inactive", "not_authed" };

        void UpdateSlack()
        {
            if (!slackQ.TryDequeue(out var item)) return;
            var (kind, data) = item;
            if (kind == "ok")
            {
                if (slackAnnounce)
                {
                    slackAnnounce = false;
                    var (team, _) = ((string, string))data;
                    Say($"Slack 연결 완료! ({team})\n멘션이나 DM이 오면 알려 드릴게요.", 6);
                }
            }
            else if (kind == "err")
            {
                string msg = (string)data;
                if (msg != slackErr)  // 같은 오류를 1분마다 반복해서 말하지 않게
                {
                    slackErr = msg;
                    string hint = SLACK_AUTH_ERRORS.Contains(msg)
                        ? "\n토큰이 만료됐거나 앱이 지워졌어요.\n설정에서 Slack 알림을 다시 설정해 주세요." : "";
                    Say($"Slack 을 확인하지 못했어요. ({msg}){hint}", 8);
                    if (hint.Length > 0) StopSlack();
                }
            }
            else if (kind == "new")
            {
                var msgs = (List<SlackMsg>)data;
                slackErr = null;
                var kinds = msgs.Select(m => m.Kind).ToHashSet();
                string what = kinds.SetEquals(new[] { "DM" }) ? "DM" : kinds.SetEquals(new[] { "멘션" }) ? "멘션" : "멘션·DM";
                // DM·멘션 모두 보낸 사람만 보여 줌 (화면을 보는 다른 사람에게 내용이 보이지 않게)
                var lines = new List<string> { $"Slack {what} {msgs.Count}개 왔어요!" };
                lines.AddRange(msgs.Skip(Math.Max(0, msgs.Count - 3)).Select(m => $"· {T.Cut(m.Who, 10)}"));
                lines.Add("(누르면 Slack 을 열어요)");
                Say(string.Join("\n", lines), 12);
                slackNoticeUntil = T.Now() + 12;
                slackOpenTo = msgs[^1].Channel;
                if (state is "idle" or "walk" or "sleep" or "home" && pomoPhase != "focus")
                    SetState("happy", 1.2);
            }
        }

        /// Slack 데스크톱 앱에서 마지막으로 온 대화를 엶 (안 되면 Slack 창만 앞으로)
        void OpenSlack()
        {
            slackNoticeUntil = 0;
            HideBubble();
            string team = slack?.Team;
            if (!string.IsNullOrEmpty(team) && !string.IsNullOrEmpty(slackOpenTo))
            {
                try
                {
                    Process.Start(new ProcessStartInfo($"slack://channel?team={team}&id={slackOpenTo}") { UseShellExecute = true });
                    return;
                }
                catch (Exception) { }
            }
            var hwnd = Win32.FindAppWindow("slack.exe");
            if (hwnd != IntPtr.Zero) Win32.BringToFront(hwnd);
            else Say("Slack 앱을 찾지 못했어요.", 3);
        }

        /// Slack 알림 설정: 앱 만들기 안내 + 사용자 토큰(xoxp-) 붙여넣기
        void SlackSetup()
        {
            var d = new DialogWindow("Slack 알림 설정");
            dialog = d;
            var f = d.Body;
            f.Children.Add(Ui.Lbl("나를 멘션하거나 DM이 오면 알려 드리려면 Slack '사용자 토큰'이 필요해요. (읽기 전용)\n"
                                 + "1. 아래 링크에서 Create New App → From a manifest → 내 워크스페이스 선택\n"
                                 + "2. 'manifest 복사' 버튼으로 복사한 내용을 붙여넣고 Create\n"
                                 + "3. Install to Workspace → 허용  (막혀 있으면 관리자 승인이 필요해요)\n"
                                 + "4. OAuth & Permissions 의 'User OAuth Token' (xoxp-로 시작)을 아래에 붙여넣기"));
            var warn = Ui.Warn();
            warn.TextWrapping = TextWrapping.Wrap;

            void CopyManifest()
            {
                string text;
                try { text = File.ReadAllText(Cfg.SLACK_MANIFEST); }
                catch (Exception)
                {
                    warn.Text = "data 폴더에 slack_manifest.yaml 파일이 없어요.";
                    return;
                }
                try { Clipboard.SetText(text); } catch (Exception) { }
                warn.Text = "manifest 를 복사했어요. Slack 앱 만들기 화면에 붙여넣으세요.";
            }

            f.Children.Add(Ui.M(Ui.Row(Ui.Link("https://api.slack.com/apps", () => Win32.OpenUrl("https://api.slack.com/apps")),
                Ui.M(Ui.Btn("manifest 복사", CopyManifest), 12, 0, 0, 0)), 0, 4, 0, 8));
            var form = new Ui.Form();
            var tok = form.Add("사용자 토큰", Ui.Pw(46));
            f.Children.Add(form.G);
            f.Children.Add(Ui.M(Ui.Note("토큰은 이 PC의 내 Windows 계정에서만 풀 수 있게 암호화해서 저장해요.\n"
                                      + "메시지는 읽기만 하고 읽음 처리하지 않아요."), 0, 8, 0, 8));

            void Save()
            {
                string t = tok.Password.Trim();
                if (!t.StartsWith("xoxp-"))
                {
                    warn.Text = "'User OAuth Token' 은 xoxp- 로 시작해요. (xoxb- 봇 토큰은 안 돼요)";
                    return;
                }
                Secrets.SaveSecret(Cfg.SLACK_TOKEN, new JsonObject { ["token"] = t });
                d.Close();
                slackAnnounce = true;
                Say("Slack 에 연결해 볼게요...", 3);
                StartSlack(t);
            }

            var btns = Ui.Row(Ui.M(Ui.Btn("저장", Save, 8), 4, 0, 4, 0), Ui.Btn("취소", d.Close, 8));
            btns.HorizontalAlignment = HorizontalAlignment.Right;
            f.Children.Add(btns);
            f.Children.Add(Ui.M(warn, 0, 6, 0, 0));
            tok.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) Save();
            };
            d.Show();
            tok.Focus();
        }

        void MailOff()
        {
            StopMail();
            try { File.Delete(Cfg.MAIL_CFG); } catch (Exception) { }
            Say("메일 알림을 껐어요.\n저장된 로그인 정보도 지웠어요.", 3);
        }

        void UpdateMail()
        {
            if (!mailQ.TryDequeue(out var item)) return;
            var (kind, data) = item;
            if (mail == null) return;
            if (kind == "auth")
            {
                StopMail();
                Say("Gmail 로그인에 실패했어요.\n주소와 앱 비밀번호를 확인해 주세요.\n(우클릭 → 설정·기타 → 설정 → Gmail 알림 설정)", 8);
                return;
            }
            if (kind != "ok") return;  // 일시적인 네트워크 오류는 다음 확인 때 다시 시도
            var res = (MailResult)data;
            var b = res.Brief;
            if (b != null && b.Vacations != null)
                ApplyVacations(b.Vacations, "mail");  // 메일에 적힌 내 연차를 휴일로 (이미 연 브리핑이어도)
            if (b != null && b.Uid != briefSeen && (brief == null || brief.Uid != b.Uid))
            {
                brief = b;  // 아직 안 연 새 오전 브리핑
                briefSince = T.Now();
                if (briefAutoVar.Get())
                    // 자리에 있으면 바로, 자리를 비웠으면 돌아와서 마우스·키보드를 건드릴 때 열림 (UpdateBrief)
                    Say("오전 브리핑이 도착했어요!\n열어 드릴게요.", 6);
                else
                    Say("오전 브리핑이 도착했어요!\n저를 클릭하면 열어 드릴게요.", 10);
                if (state is "idle" or "walk" or "sleep") SetState("happy", 1.2);
            }
            var uids = res.Uids.ToHashSet();
            bool first = mailKnown == null;
            var nw = first ? new HashSet<string>() : uids.Except(mailKnown).ToHashSet();
            mailKnown = uids;
            mailRecent = res.Recent;
            if (uids.Count == 0)
            {
                hasLetter = false;
                if (first && brief == null)  // 브리핑 도착 알림이 있으면 그걸 가리지 않게
                    Say("Gmail 연결 완료!\n새 메일이 오면 물어다 드릴게요.", 4);
                return;
            }
            if (first)
            {
                hasLetter = true;
                if (brief == null) Say($"안 읽은 메일이 {uids.Count}통 있어요.\n저를 클릭해 보세요.", 4);  // 브리핑 알림이 먼저
            }
            else if (nw.Count > 0)
            {
                hasLetter = true;
                var (who, subject) = res.Recent.Count > 0 ? res.Recent[0] : ("", "");
                Say($"메일 왔어요!\n{who}\n「{T.Cut(subject, 40)}」", 7);
                if (state is "idle" or "walk" or "sleep") SetState("happy", 1.0);
            }
        }

        /// '앱 모드'(주소창·탭 없는 창)를 지원하는 브라우저 실행 파일: Chrome 먼저, 없으면 Edge
        static string AppBrowser()
        {
            foreach (var exe in new[] { "chrome.exe", "msedge.exe" })
                foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
                {
                    try
                    {
                        using var k = hive.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{exe}");
                        if (k?.GetValue(null) is string path && File.Exists(path)) return path;
                    }
                    catch (Exception) { }
                }
            return null;
        }

        /// 브리핑·클로드 새 대화 열기. '전용 창'이 켜져 있으면 Chrome 앱 모드로 그 페이지만 띄우는 창을 엶
        void OpenAppUrl(string url)
        {
            if (briefAppVar.Get())
            {
                string exe = AppBrowser();
                if (exe != null)
                {
                    try
                    {
                        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
                        psi.ArgumentList.Add($"--app={url}");
                        psi.ArgumentList.Add("--window-size=980,900");
                        Process.Start(psi);
                        return;
                    }
                    catch (Exception) { }
                }
            }
            Win32.OpenUrl(url);  // 끄거나 브라우저를 못 찾으면 평소 브라우저 탭으로
        }

        void BriefClick()
        {
            string uid = brief.Uid, url = brief.Url;
            OpenAppUrl(url);
            briefSeen = uid;
            brief = null;
            lastBriefUrl = url;
            SavePet();
            Say("오전 브리핑을 열었어요!\n좋은 하루 보내요.", 4);
        }

        void ReopenBrief()
        {
            if (!string.IsNullOrEmpty(lastBriefUrl))
            {
                OpenAppUrl(lastBriefUrl);
                Say("오전 브리핑을 다시 열었어요.", 3);
            }
            else
                Say("아직 받은 오전 브리핑이 없어요.", 3);
        }
    }
}

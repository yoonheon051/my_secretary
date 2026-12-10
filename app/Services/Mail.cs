// Gmail(IMAP) 알림 확인, 오전 브리핑 메일·휴가 일정 찾기 (Python 판 mascot/mail.py)
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MimeKit;

namespace MySecretary
{
    public class Brief
    {
        public string Uid, Url;
        public HashSet<string> Vacations;  // 메일에 적힌 내 연차 (줄이 없으면 null)
    }

    public class MailResult
    {
        public List<string> Uids;
        public List<(string who, string subject)> Recent;
        public Brief Brief;
    }

    /// 백그라운드에서 받은편지함의 안 읽은 메일을 확인 (읽음 처리하지 않음).
    /// 예외: 오전 브리핑 알림 메일([NAMOL-BRIEF], 나 → 나)만 읽음 + 보관 처리하고, 7일 지난 것은 휴지통으로
    public class MailChecker
    {
        public const string BRIEF_MARK = "[NAMOL-BRIEF]";
        static readonly Regex BRIEF_URL_RE = new(@"https://claude\.ai/(?:code/)?artifact/[\w-]+");

        readonly string addr, password;
        readonly ConcurrentQueue<(string kind, object data)> outq;
        public readonly ManualResetEventSlim StopEvt = new(false);
        public int Archived, Trashed;  // 보관·휴지통 처리한 브리핑 알림 메일 수 (확인용)

        public MailChecker(string addr, string password, ConcurrentQueue<(string, object)> outq)
        {
            this.addr = addr;
            this.password = password.Replace(" ", "");
            this.outq = outq;
        }

        public void Start() => new Thread(Run) { IsBackground = true, Name = "mail" }.Start();

        void Run()
        {
            while (!StopEvt.IsSet)
            {
                try
                {
                    var result = Check();
                    if (!StopEvt.IsSet) outq.Enqueue(("ok", result));
                }
                catch (MailKit.Security.AuthenticationException e)
                {
                    if (!StopEvt.IsSet) outq.Enqueue(("auth", e.Message));
                    return;
                }
                catch (Exception e)  // 네트워크 끊김 등: 다음 주기에 다시 시도
                {
                    if (!StopEvt.IsSet) outq.Enqueue(("err", e.Message));
                }
                StopEvt.Wait(TimeSpan.FromSeconds(Cfg.MAIL_POLL_SEC));
            }
        }

        static IEnumerable<string> MailTexts(MimeMessage msg)
        {
            foreach (var part in msg.BodyParts.OfType<TextPart>())
            {
                string t = null;
                try { t = part.Text; } catch (Exception) { }
                if (t != null) yield return t;
            }
        }

        /// 브리핑 알림 메일의 'NAMOL-연차: 2026-11-02, 2026-11-10' 줄에서 날짜들. 줄이 없으면 null ('없음'이면 빈 집합)
        static HashSet<string> FindVacations(MimeMessage msg)
        {
            foreach (var text in MailTexts(msg))
                foreach (var line in Regex.Split(text, @"[\r\n]|<br\s*/?>"))
                {
                    int i = line.IndexOf(Cfg.VACATION_MARK, StringComparison.Ordinal);
                    if (i >= 0)
                        return Regex.Matches(line.Substring(i + Cfg.VACATION_MARK.Length), @"\d{4}-\d{2}-\d{2}")
                            .Select(m => m.Value).ToHashSet();
                }
            return null;
        }

        /// 메일 본문에서 오전 브리핑(claude.ai 아티팩트) 링크 찾기
        static string FindBriefUrl(MimeMessage msg)
        {
            foreach (var text in MailTexts(msg))
            {
                var m = BRIEF_URL_RE.Match(text);
                if (m.Success) return m.Value;
            }
            return null;
        }

        MailResult Check()
        {
            using var m = new ImapClient { Timeout = 20000 };
            m.Connect("imap.gmail.com", 993, MailKit.Security.SecureSocketOptions.SslOnConnect);
            m.Authenticate(addr, password);
            // 오전 브리핑 알림 메일 (최근 7일). 읽고 보관 처리해도 찾을 수 있게 '전체보관함'에서 찾음
            var since = DateTime.Today.AddDays(-7);
            var briefQuery = SearchQuery.SubjectContains(BRIEF_MARK).And(SearchQuery.DeliveredAfter(since));
            Brief brief = null;
            IMailFolder allBox = null;
            try
            {
                if ((m.Capabilities & ImapCapabilities.SpecialUse) != 0 || (m.Capabilities & ImapCapabilities.XList) != 0)
                    allBox = m.GetFolder(SpecialFolder.All);
            }
            catch (Exception) { allBox = null; }
            var box = allBox ?? m.Inbox;
            box.Open(allBox != null ? FolderAccess.ReadWrite : FolderAccess.ReadOnly);
            var found = box.Search(briefQuery).ToList();
            // 내가 나에게 보낸 브리핑 알림 메일은 읽음 + 보관(받은편지함 라벨 떼기)해서 받은편지함에 안 쌓이게 함.
            // Gmail 은 전체보관함에서만 '받은편지함' 라벨을 뗄 수 있음. 보관해도 여기(전체보관함)서 계속 찾을 수 있음
            if (allBox != null)
            {
                var mine = box.Search(briefQuery.And(SearchQuery.FromContains(addr)).And(SearchQuery.GMailRawSearch("in:inbox"))).ToList();
                if (mine.Count > 0)
                {
                    box.AddFlags(mine, MessageFlags.Seen, true);
                    box.RemoveLabels(mine, new[] { "\\Inbox" }, true);
                    Archived += mine.Count;
                }
                // 오래된 브리핑 알림 메일(나 → 나)은 휴지통으로 (보낸편지함에 쌓이지 않게). 휴지통에서 30일간은 되살릴 수 있음
                var old = box.Search(SearchQuery.SubjectContains(BRIEF_MARK).And(SearchQuery.DeliveredBefore(since)).And(SearchQuery.FromContains(addr))).ToList();
                if (old.Count > 0)
                {
                    box.AddLabels(old, new[] { "\\Trash" }, true);
                    Trashed += old.Count;
                }
            }
            if (found.Count > 0)
            {
                var uid = found[^1];
                var msg = box.GetMessage(uid);  // BODY.PEEK[] 로 받아서 읽음 처리되지 않음
                string url = msg != null ? FindBriefUrl(msg) : null;
                if (url != null)
                    brief = new Brief { Uid = uid.Id.ToString(), Url = url, Vacations = FindVacations(msg) };
            }
            // 받은편지함: 브리핑 알림 메일은 일반 '메일 왔어요' 알림에서 뺌
            if (box != m.Inbox) box.Close();
            m.Inbox.Open(FolderAccess.ReadOnly);
            var briefUids = m.Inbox.Search(briefQuery).Select(u => u.Id).ToHashSet();
            var uids = m.Inbox.Search(SearchQuery.NotSeen).Where(u => !briefUids.Contains(u.Id)).ToList();
            var recent = new List<(string, string)>();
            var last3 = uids.Skip(Math.Max(0, uids.Count - 3)).Reverse().ToList();
            if (last3.Count > 0)
            {
                var sums = m.Inbox.Fetch(last3, MessageSummaryItems.Envelope | MessageSummaryItems.UniqueId);
                foreach (var u in last3)
                {
                    var s = sums.FirstOrDefault(x => x.UniqueId == u);
                    if (s?.Envelope == null) continue;
                    var from = s.Envelope.From.Mailboxes.FirstOrDefault();
                    string who = from == null ? "" : (string.IsNullOrEmpty(from.Name) ? from.Address : from.Name);
                    string subject = string.IsNullOrEmpty(s.Envelope.Subject) ? "(제목 없음)" : s.Envelope.Subject;
                    recent.Add((who, subject));
                }
            }
            m.Disconnect(true);
            return new MailResult { Uids = uids.Select(u => u.Id.ToString()).ToList(), Recent = recent, Brief = brief };
        }
    }
}

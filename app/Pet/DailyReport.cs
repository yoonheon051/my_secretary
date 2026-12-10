// 일일 업무 창 (Notion 을 열지 않고 메모장처럼 쓰고 저장·마감) (Python 판 pet/daily_report.py)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace MySecretary
{
    public partial class Pet
    {
        Window repWin;
        TextBlock repTitle, repStatus, repWarn;
        TextBox repText;
        Button repSaveBtn, repDoneBtn;
        ReportData repData;
        string repUrl;
        bool repCarried, repDirty, repLoading;

        /// Ctrl+Alt+D: 오늘 내 일일 업무를 메모장처럼 바로 쓰고 저장
        void DailyReport()
        {
            if (!notion.Connected)
            {
                Say("Notion 이 연결돼 있어야 일일 업무를 쓸 수 있어요.", 4);
                return;
            }
            if (repWin != null)
            {
                repWin.Activate();
                repText.Focus();
                return;
            }
            var d = new DialogWindow("일일 업무 - Notion", 14, 12);
            dialog = repWin = d;
            d.Closed += (s, e) =>
            {
                repWin = null;
                if (dialog == d) dialog = null;
            };
            var f = d.Body;
            repTitle = Ui.Lbl("오늘 일일 업무", 10, true);
            f.Children.Add(repTitle);
            // 칸 제목(■ 1. ...)은 글 그대로 보이게 하고, 줄 하나가 Notion 글머리 하나
            repText = new TextBox
            {
                Width = 520, Height = 300, FontFamily = Theme.Font, FontSize = Theme.Pt(10), TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = true, Background = Theme.B(Theme.UI_FIELD), Foreground = Theme.B(Theme.UI_TEXT),
                BorderBrush = Theme.B(Theme.UI_LINE), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 4, 0, 4),
                VerticalScrollBarVisibility = ScrollBarVisibility.Visible, IsUndoEnabled = true,
            };
            repText.TextChanged += (s, e) =>
            {
                if (!repLoading) repDirty = true;
            };
            repText.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    ReportSave();
                    e.Handled = true;
                }
            };
            f.Children.Add(repText);
            var bar = new DockPanel();
            repStatus = Ui.Note("");
            repSaveBtn = Ui.Btn("저장 (Ctrl+S)", ReportSave, 12);
            repDoneBtn = Ui.Btn("마감 (Done)", ReportToggleDone);
            var btns = Ui.Row(Ui.M(repSaveBtn, 2, 0, 2, 0), Ui.M(Ui.Btn("새로고침", ReportReload), 0, 0, 2, 0), Ui.M(repDoneBtn, 0, 0, 2, 0),
                Ui.Btn("Notion 에서 열기", () =>
                {
                    if (repUrl != null) Win32.OpenUrl(repUrl);
                }));
            DockPanel.SetDock(btns, Dock.Right);
            bar.Children.Add(btns);
            bar.Children.Add(repStatus);
            f.Children.Add(bar);
            repWarn = Ui.Warn();
            f.Children.Add(repWarn);
            f.Children.Add(Ui.M(Ui.Note("메모장처럼 쓰세요: Enter 로 새 줄 · 줄 하나가 Notion 글머리 하나 · ■ 칸 제목 줄은 지우지 마세요"), 0, 2, 0, 0));
            repData = null;
            repUrl = null;
            repCarried = false;
            repDirty = false;
            d.Show();
            repText.Focus();
            RefreshReport();
        }

        bool ReportAlive() => repWin != null;

        void RefreshReport()
        {
            if (ReportAlive())
            {
                repStatus.Text = "불러오는 중...";
                GcalRun("report_view", () => notion.ReadReport());
            }
        }

        bool ReportDirty() => ReportAlive() && repDirty;

        void ReportReload()
        {
            if (ReportDirty() && !Ui.AskYesNo(repWin, "새로고침", "저장하지 않은 내용이 사라져요. 그래도 새로 불러올까요?"))
                return;
            RefreshReport();
        }

        void ShowReport(ReportData data, Exception err = null)
        {
            if (!ReportAlive()) return;
            if (err != null)
            {
                repStatus.Text = $"불러오지 못했어요: {Err(err, 60)}";
                return;
            }
            repData = data;
            repLoading = true;
            try
            {
                repText.IsReadOnly = false;
                if (!data.Exists)
                {
                    repText.Text = "오늘 일일 업무 칸이 아직 없어요 (휴일이거나 아직 안 만들어졌어요).";
                    repText.IsReadOnly = true;
                    repUrl = null;
                    repStatus.Text = "";
                    repSaveBtn.IsEnabled = false;
                    repDirty = false;
                    return;
                }
                repSaveBtn.IsEnabled = true;
                repUrl = data.Url;
                bool carried = false;
                var all = new List<string>();
                for (int s = 0; s < 3; s++)
                {
                    all.Add($"■ {NotionClient.REPORT_SECTIONS[s]}");
                    var lines = data.Sections[s].Select(b => b.Text).ToList();
                    while (lines.Count > 1 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
                    if (s == 0 && data.Carry != null && data.Carry.Count > 0 && !repCarried)
                    {
                        lines = new List<string>(data.Carry);  // 지난 '익일 업무 계획' 미리 채움 (저장 전엔 Notion 에 안 올라감)
                        carried = true;
                    }
                    all.AddRange(lines);
                }
                repText.Text = string.Join("\n", all);
                repDirty = carried;
                if (carried) repCarried = true;
                bool done = data.Status == "Done";
                repDoneBtn.Content = done ? "마감 취소" : "마감 (Done)";
                repTitle.Text = $"오늘 일일 업무 · {(done ? "마감함 ✔" : string.IsNullOrEmpty(data.Status) ? "작성 중" : data.Status)}";
                repStatus.Text = carried ? "지난 '익일 업무 계획'을 채웠어요 · 저장해야 올라가요" : $"{DateTime.Now:HH:mm} 기준";
                repWarn.Text = "";
            }
            finally
            {
                repLoading = false;
            }
        }

        /// 메모장 글을 칸별 줄 목록으로. 칸 제목이 없어졌으면 null
        List<string>[] ReportParse()
        {
            var outl = new[] { new List<string>(), new List<string>(), new List<string>() };
            int? cur = null;
            var seen = new List<int>();
            foreach (var line in repText.Text.Replace("\r\n", "\n").Split('\n'))
            {
                string s = line.Trim();
                if (s.StartsWith("■"))
                {
                    string num = T.Cut(s.Substring(1).Trim(), 1);
                    if (num is "1" or "2" or "3")
                    {
                        cur = int.Parse(num) - 1;
                        seen.Add(cur.Value);
                        continue;
                    }
                }
                if (cur == null)
                {
                    if (s.Length > 0) return null;
                    continue;
                }
                if (s.Length > 0)
                    outl[cur.Value].Add(s.StartsWith("•") ? s.TrimStart('•').Trim() : s);
            }
            return seen.SequenceEqual(new[] { 0, 1, 2 }) ? outl : null;
        }

        void ReportSave()
        {
            if (!ReportAlive() || repData == null || !repData.Exists) return;
            var texts = ReportParse();
            if (texts == null)
            {
                repWarn.Text = "■ 1. / ■ 2. / ■ 3. 칸 제목 줄이 있어야 저장돼요. (Ctrl+Z 로 되돌릴 수 있어요)";
                return;
            }
            repWarn.Text = "";
            repStatus.Text = "Notion 에 저장하는 중...";
            repText.IsReadOnly = true;
            repSaveBtn.IsEnabled = false;
            GcalRun("report_edit", () => notion.SaveReport(texts));
        }

        void ReportToggleDone()
        {
            if (ReportDirty())
            {
                repWarn.Text = "먼저 저장해 주세요 (Ctrl+S).";
                return;
            }
            bool done = repData != null && repData.Status == "Done";
            repStatus.Text = "바꾸는 중...";
            GcalRun("report_edit", () => notion.SetReportStatus(done ? "In progress" : "Done"));
        }
    }
}

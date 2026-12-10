// 말풍선 (Python 판 pet/bubble.py)
using System;
using System.Windows;
using System.Windows.Controls;

namespace MySecretary
{
    public partial class Pet
    {
        OverlayWindow bubble;
        TextBlock blabel;
        double bubbleUntil;
        (int x, int y)? bubblePos;
        (int w, int h) bubbleSize;

        void BuildBubble()
        {
            bubble = new OverlayWindow(S, transparent: false) { SizeToContent = SizeToContent.WidthAndHeight };
            blabel = new TextBlock
            {
                FontFamily = Theme.Font,
                FontSize = Theme.Pt(10),
                Background = Theme.B(Theme.UI_BG),
                Foreground = Theme.B(Theme.UI_TEXT),
                Padding = new Thickness(10, 6, 10, 6),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 260 + 20,
            };
            bubble.Content = new Border { Padding = new Thickness(1), Background = Theme.B(Theme.UI_LINE), Child = blabel };  // 1px 테두리 (상태 카드와 같은 색)
            blabel.MouseLeftButtonUp += (s, e) => BubbleClick();
        }

        /// 말풍선 클릭: Claude·Slack 알림이면 그 창을 앞으로 띄우고, 아니면 그냥 닫기
        void BubbleClick()
        {
            if (T.Now() < claudeNoticeUntil) OpenClaude();
            else if (T.Now() < slackNoticeUntil) OpenSlack();
            else HideBubble();
        }

        void OpenClaude()
        {
            claudeNoticeUntil = 0;
            HideBubble();
            IntPtr hwnd;
            try { hwnd = Win32.FindClaudeWindow(); }
            catch (Exception) { hwnd = IntPtr.Zero; }
            if (hwnd != IntPtr.Zero) Win32.BringToFront(hwnd);
            else Say("Claude 창을 찾지 못했어요.", 3);
        }

        void Say(string text, double secs = 4)
        {
            claudeNoticeUntil = slackNoticeUntil = 0;  // 다른 말을 하면 '알림 클릭' 은 끝
            blabel.Text = text;
            bubbleUntil = T.Now() + secs;
            bubble.ShowNA();
            bubble.UpdateLayout();
            bubbleSize = ((int)Math.Round(bubble.ActualWidth * S), (int)Math.Round(bubble.ActualHeight * S));
            bubblePos = null;
            PlaceBubble(T.Now());
            Restack();  // 말풍선을 나몰빼미보다 앞으로
        }

        void HideBubble()
        {
            bubbleUntil = 0;
            bubble.Hide();
            bubblePos = null;
        }

        void PlaceBubble(double now)
        {
            if (bubbleUntil == 0) return;
            if (now >= bubbleUntil)
            {
                HideBubble();
                return;
            }
            var (bw, bh) = bubbleSize;
            int bx = (int)(x + W / 2.0 - bw / 2.0);
            bx = (int)Math.Max(monLeft, Math.Min(bx, monRight - bw));  // 지금 모니터 안에
            int by = (int)(y + sinkNow + head - bh);  // 둥지에 앉아 가라앉은 만큼 머리도 낮아짐
            if (state == "pet" || claudeBusy)  // 쓰다듬는 손·고민 구름이 가려지지 않게 그 위로
                by -= head;
            if (by < top) by = (int)(y + H);
            if (inBall)  // 볼 안에 있는 동안은 볼 위에 말풍선
            {
                bx = (int)Math.Max(monLeft, Math.Min((int)(ballCx - bw / 2.0), monRight - bw));
                by = (int)(ballCy - ballR - ballZroom - bh - 4 * S);
            }
            if (bubblePos != (bx, by))
            {
                bubblePos = (bx, by);
                bubble.MovePx(bx, by);
            }
        }
    }
}

// tkinter Canvas 처럼 쓰는 그리기 판: 타원·호·다각형·선·그림을 실제 픽셀 좌표로 쌓아 두고 한 번에 그림.
// Python 판의 그리기 코드를 거의 그대로 옮길 수 있게 같은 모양의 함수(Oval, Arc, Polygon(smooth), Line ...)를 둠.
// 차이: tkinter 는 투명색(#ff00fe) 한 가지로 배경을 뚫었지만, 여기는 픽셀마다 투명도가 있어서 가장자리가 매끄러움
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MySecretary
{
    public class Painter : FrameworkElement
    {
        readonly List<Action<DrawingContext>> ops = new();
        public readonly double S;  // 실제 픽셀 / WPF 단위 (화면 배율)
        public int PxW { get; private set; }
        public int PxH { get; private set; }

        public Painter(double s)
        {
            S = s;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            RenderOptions.SetEdgeMode(this, EdgeMode.Unspecified);
            SnapsToDevicePixels = false;
        }

        public void SetSizePx(int w, int h)
        {
            PxW = w;
            PxH = h;
            Width = w / S;
            Height = h / S;
        }

        /// tkinter 의 delete("all")
        public void Clear()
        {
            ops.Clear();
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            // 판 전체를 투명하지 않은 (거의 안 보이는) 사각형으로 덮지 않음: 그린 곳만 마우스를 받음 (tk 의 투명색 창과 같음)
            dc.PushTransform(new ScaleTransform(1 / S, 1 / S));
            foreach (var op in ops)
                op(dc);
            dc.Pop();
        }

        // ---------- 색 ----------
        static readonly Dictionary<string, SolidColorBrush> brushes = new();

        public static Color ParseColor(string c)
        {
            if (c == "white") return Colors.White;
            if (c == "black") return Colors.Black;
            if (c.StartsWith("#") && c.Length == 4)  // #rgb
                c = "#" + c[1] + c[1] + c[2] + c[2] + c[3] + c[3];
            return (Color)ColorConverter.ConvertFromString(c);
        }

        public static SolidColorBrush Brush(string c, double alpha = 1.0)
        {
            if (string.IsNullOrEmpty(c)) return null;
            string key = alpha >= 1 ? c : c + "@" + alpha.ToString(CultureInfo.InvariantCulture);
            if (!brushes.TryGetValue(key, out var b))
            {
                var col = ParseColor(c);
                if (alpha < 1) col.A = (byte)Math.Round(255 * alpha);
                b = new SolidColorBrush(col);
                b.Freeze();
                brushes[key] = b;
            }
            return b;
        }

        static Pen MakePen(string color, double width, string cap = "butt", string join = "round")
        {
            if (string.IsNullOrEmpty(color) || width <= 0) return null;
            var p = new Pen(Brush(color), width)
            {
                StartLineCap = cap == "round" ? PenLineCap.Round : cap == "projecting" ? PenLineCap.Square : PenLineCap.Flat,
                LineJoin = join == "miter" ? PenLineJoin.Miter : join == "bevel" ? PenLineJoin.Bevel : PenLineJoin.Round,
            };
            p.EndLineCap = p.StartLineCap;
            p.Freeze();
            return p;
        }

        static Point[] Pts(double[] xy)
        {
            var p = new Point[xy.Length / 2];
            for (int i = 0; i < p.Length; i++)
                p[i] = new Point(xy[2 * i], xy[2 * i + 1]);
            return p;
        }

        static Point Mid(Point a, Point b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

        /// tkinter 의 smooth=True 와 같은 곡선: 이웃한 두 점의 중간을 지나고 원래 점을 조절점으로 쓰는 2차 곡선
        static Geometry PathOf(Point[] p, bool closed, bool smooth)
        {
            var fig = new PathFigure { IsClosed = closed, IsFilled = closed };
            int n = p.Length;
            if (closed && n > 2 && p[0] == p[n - 1])
            {
                Array.Resize(ref p, n - 1);
                n--;
            }
            if (!smooth || n < 3)
            {
                fig.StartPoint = p[0];
                for (int i = 1; i < n; i++)
                    fig.Segments.Add(new LineSegment(p[i], true));
            }
            else if (closed)
            {
                fig.StartPoint = Mid(p[n - 1], p[0]);
                for (int i = 0; i < n; i++)
                    fig.Segments.Add(new QuadraticBezierSegment(p[i], Mid(p[i], p[(i + 1) % n]), true));
            }
            else
            {
                fig.StartPoint = p[0];
                for (int k = 1; k <= n - 2; k++)
                {
                    var end = k == n - 2 ? p[n - 1] : Mid(p[k], p[k + 1]);
                    fig.Segments.Add(new QuadraticBezierSegment(p[k], end, true));
                }
            }
            var g = new PathGeometry();
            g.Figures.Add(fig);
            g.Freeze();
            return g;
        }

        // ---------- tkinter Canvas 와 같은 모양의 그리기 ----------
        public void Oval(double x0, double y0, double x1, double y1, string fill, string outline = "", double width = 1)
        {
            var b = Brush(fill);
            var pen = MakePen(outline, width);
            var c = new Point((x0 + x1) / 2, (y0 + y1) / 2);
            double rx = Math.Abs(x1 - x0) / 2, ry = Math.Abs(y1 - y0) / 2;
            ops.Add(dc => dc.DrawEllipse(b, pen, c, rx, ry));
        }

        public void Rect(double x0, double y0, double x1, double y1, string fill, string outline = "", double width = 1)
        {
            var b = Brush(fill);
            var pen = MakePen(outline, width);
            var r = new Rect(new Point(x0, y0), new Point(x1, y1));
            ops.Add(dc => dc.DrawRectangle(b, pen, r));
        }

        /// tkinter create_arc 모양의 도형: 각도는 3시 방향에서 시계 반대로 (도), style = pieslice / chord / arc
        public static Geometry ArcGeom(double x0, double y0, double x1, double y1, double start, double extent, string style)
        {
            double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2, rx = Math.Abs(x1 - x0) / 2, ry = Math.Abs(y1 - y0) / 2;
            Point P(double a) => new(cx + rx * Math.Cos(a * Math.PI / 180), cy - ry * Math.Sin(a * Math.PI / 180));
            bool closed = style != "arc";
            var fig = new PathFigure { StartPoint = P(start), IsClosed = closed, IsFilled = closed };
            fig.Segments.Add(new ArcSegment(P(start + extent), new Size(rx, ry), 0, Math.Abs(extent) > 180,
                extent > 0 ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true));
            if (style == "pieslice")
                fig.Segments.Add(new LineSegment(new Point(cx, cy), true));
            var g = new PathGeometry();
            g.Figures.Add(fig);
            g.Freeze();
            return g;
        }

        public void Arc(double x0, double y0, double x1, double y1, double start, double extent, string style,
                        string fill, string outline = "", double width = 1)
        {
            if (Math.Abs(extent) < 1e-6) return;
            var g = ArcGeom(x0, y0, x1, y1, start, extent, style);
            var b = style != "arc" ? Brush(fill) : null;
            var pen = MakePen(outline, width);
            ops.Add(dc => dc.DrawGeometry(b, pen, g));
        }

        /// 아무 도형이나 (우산처럼 도형끼리 빼서 만든 모양)
        public void Geo(Geometry g, string fill, string outline = "", double width = 1)
        {
            if (g.CanFreeze) g.Freeze();
            var b = Brush(fill);
            var pen = MakePen(outline, width);
            ops.Add(dc => dc.DrawGeometry(b, pen, g));
        }

        /// tkinter create_polygon (alpha < 1 이면 반투명 채우기: tk 의 stipple 대신)
        public void Polygon(double[] xy, string fill, string outline = "", double width = 1, bool smooth = false,
                            double alpha = 1.0, string join = "round")
        {
            if (xy.Length < 6) return;
            var g = PathOf(Pts(xy), true, smooth);
            var b = Brush(fill, alpha);
            var pen = MakePen(outline, width, "butt", join);
            ops.Add(dc => dc.DrawGeometry(b, pen, g));
        }

        public void Polygon(IList<Point> pts, string fill, string outline = "", double width = 1, bool smooth = false)
        {
            var xy = new double[pts.Count * 2];
            for (int i = 0; i < pts.Count; i++)
            {
                xy[2 * i] = pts[i].X;
                xy[2 * i + 1] = pts[i].Y;
            }
            Polygon(xy, fill, outline, width, smooth);
        }

        /// tkinter create_line (fill 이 선 색)
        public void Line(double[] xy, string fill, double width = 1, bool smooth = false, string cap = "butt", string join = "round")
        {
            if (xy.Length < 4) return;
            var g = PathOf(Pts(xy), false, smooth);
            var pen = MakePen(fill, width, cap, join);
            ops.Add(dc => dc.DrawGeometry(null, pen, g));
        }

        public void Line(IList<Point> pts, string fill, double width = 1, bool smooth = false, string cap = "butt", string join = "round")
        {
            var xy = new double[pts.Count * 2];
            for (int i = 0; i < pts.Count; i++)
            {
                xy[2 * i] = pts[i].X;
                xy[2 * i + 1] = pts[i].Y;
            }
            Line(xy, fill, width, smooth, cap, join);
        }

        /// tkinter create_image (anchor 는 nw 또는 center)
        public void Image(Img img, double x, double y, bool center = false)
        {
            if (img == null) return;
            var r = center ? new Rect(x - img.W / 2.0, y - img.H / 2.0, img.W, img.H) : new Rect(x, y, img.W, img.H);
            var src = img.Src;
            ops.Add(dc => dc.DrawImage(src, r));
        }

        /// 가운데 맞춘 글자 (볼 미리보기의 '?')
        public void Text(double x, double y, string text, double pt, bool bold, string fill)
        {
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Malgun Gothic"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
                pt * 96 / 72 * S, Brush(fill), 1.0);
            var at = new Point(x - ft.Width / 2, y - ft.Height / 2);
            ops.Add(dc => dc.DrawText(ft, at));
        }
    }

    /// 그림 한 장 (실제 픽셀 크기). tkinter PhotoImage 대신
    public class Img
    {
        public readonly BitmapSource Src;
        public int W => Src.PixelWidth;
        public int H => Src.PixelHeight;

        public Img(BitmapSource src)
        {
            if (src.CanFreeze && !src.IsFrozen) src.Freeze();
            Src = src;
        }

        /// PNG 읽기 (파일을 잡고 있지 않게 바로 메모리로)
        public static Img Load(string path)
        {
            var bi = new BitmapImage();
            using (var fs = File.OpenRead(path))
            {
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bi.StreamSource = fs;
                bi.EndInit();
            }
            bi.Freeze();
            BitmapSource src = bi;
            if (src.Format != PixelFormats.Pbgra32)
                src = new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
            // 그림 파일의 DPI 값과 상관없이 픽셀 크기 그대로 쓰도록 96 DPI 로 맞춤
            if (Math.Abs(src.DpiX - 96) > 0.01 || Math.Abs(src.DpiY - 96) > 0.01)
            {
                int stride = src.PixelWidth * 4;
                var buf = new byte[stride * src.PixelHeight];
                src.CopyPixels(buf, stride, 0);
                src = BitmapSource.Create(src.PixelWidth, src.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, buf, stride);
            }
            return new Img(src);
        }

        public static Img TryLoad(string path)
        {
            try { return path != null && File.Exists(path) ? Load(path) : null; }
            catch (Exception) { return null; }
        }

        /// 좌우반전
        public Img Flip() => new(new TransformedBitmap(Src, new ScaleTransform(-1, 1)));

        /// k 배로 부드럽게 줄이거나 늘림 (Python 판 scaled_photo 대신. 가장자리 투명도도 부드럽게)
        public Img Scaled(double k)
        {
            int tw = Math.Max(1, (int)Math.Round(W * k)), th = Math.Max(1, (int)Math.Round(H * k));
            var dv = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.Fant);
            using (var dc = dv.RenderOpen())
                dc.DrawImage(Src, new Rect(0, 0, tw, th));
            var rtb = new RenderTargetBitmap(tw, th, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            return new Img(rtb);
        }
    }
}

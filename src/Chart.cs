using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MouseMan
{
    /// <summary>A stepped line over the length of a run, with a dashed line for what it should be.</summary>
    public class Chart : FrameworkElement
    {
        const double Left = 62, Right = 8, Top = 10, Bottom = 24;

        static readonly Pen Grid = Line(Pixel.Rule, 1, false), Data = Line(Pixel.Ink, 2, false), Reference = Line(Pixel.Mid, 2, true);
        static readonly Typeface Face = new Typeface("Segoe UI");

        double[] _values = new double[0];
        double _step, _seconds, _reference;
        string _referenceName = "";
        Func<double, string> _format = v => v.ToString(CultureInfo.InvariantCulture);
        int _hover = -1;

        public Chart() { RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); }

        public void Show(double[] values, double stepSec, double reference, string referenceName, Func<double, string> format)
        {
            _values = values;
            _step = stepSec;
            _seconds = values.Length * stepSec;
            _reference = reference;
            _referenceName = referenceName;
            _format = format;
            _hover = -1;
            InvalidateVisual();
        }

        static Pen Line(Brush brush, double width, bool dashed)
        {
            var p = new Pen(brush, width) { LineJoin = PenLineJoin.Miter };
            if (dashed) { p.DashStyle = new DashStyle(new double[] { 3, 2 }, 0); p.DashCap = PenLineCap.Flat; }
            p.Freeze();
            return p;
        }

        FormattedText Text(string s, Brush brush, double size)
        {
            return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, brush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        /// <summary>A round step that gives about three gridlines.</summary>
        static double NiceStep(double max)
        {
            double raw = max / 3, mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            foreach (double m in new[] { 1.0, 2, 2.5, 5 }) if (raw <= m * mag) return m * mag;
            return 10 * mag;
        }

        double X(double sec) { return Math.Round(Left + (ActualWidth - Left - Right) * sec / _seconds); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // makes the whole area hoverable
            if (_values.Length == 0 || w < 150 || h < 60) return;

            double top = _reference;
            foreach (double v in _values) if (!double.IsNaN(v) && v > top) top = v;
            double tick = NiceStep(top * 1.05), max = Math.Ceiling(top * 1.05 / tick) * tick;
            double plot = h - Top - Bottom;
            Func<double, double> y = v => Math.Round((Top + plot * (1 - v / max)) / 2) * 2;

            for (double v = 0; v <= max + tick / 2; v += tick)
            {
                double gy = y(v) + 0.5;
                dc.DrawLine(Grid, new Point(Left, gy), new Point(w - Right, gy));
                var t = Text(_format(v), Pixel.Mid, 12);
                dc.DrawText(t, new Point(Left - 8 - t.Width, gy - t.Height / 2));
            }
            double every = _seconds <= 12 ? 2 : _seconds <= 35 ? 5 : 10;
            for (double s = 0; s <= _seconds + 0.001; s += every)
            {
                var t = Text(s.ToString("0", CultureInfo.InvariantCulture) + " s", Pixel.Mid, 12);
                dc.DrawText(t, new Point(Math.Min(X(s) - t.Width / 2, w - t.Width), h - Bottom + 6));
            }

            // Dots under the line, so breaks where the hand rested stand out.
            var area = new StreamGeometry();
            var line = new StreamGeometry();
            using (var a = area.Open())
            using (var c = line.Open())
            {
                bool open = false;
                for (int i = 0; i < _values.Length; i++)
                {
                    if (double.IsNaN(_values[i])) { open = false; continue; }
                    double x0 = X(i * _step), x1 = X((i + 1) * _step), vy = y(_values[i]);
                    if (vy < y(0)) PixelShape.Add(a, new Rect(x0, vy, x1 - x0, y(0) - vy));
                    if (open) c.LineTo(new Point(x0, vy), true, false);
                    else c.BeginFigure(new Point(x0, vy), false, false);
                    c.LineTo(new Point(x1, vy), true, false);
                    open = true;
                }
            }
            dc.DrawGeometry(Pixel.Dots(Pixel.Snap(this, 2), false, Pixel.Rule), null, area);

            double ry = y(_reference);
            dc.DrawLine(Reference, new Point(Left, ry), new Point(w - Right, ry));
            dc.DrawGeometry(null, Data, line);

            // Named on its own patch, so nothing runs through the words.
            var name = Text(_referenceName, Pixel.Ink, 12);
            double ny = ry + 6 + name.Height < h - Bottom ? ry + 6 : ry - name.Height - 6;
            dc.DrawRectangle(Pixel.Surface, null, new Rect(w - Right - name.Width - 10, ny, name.Width + 10, name.Height));
            dc.DrawText(name, new Point(w - Right - name.Width - 5, ny));

            if (_hover >= 0 && _hover < _values.Length) DrawHover(dc, y);
        }

        void DrawHover(DrawingContext dc, Func<double, double> y)
        {
            double v = _values[_hover], x = X((_hover + 0.5) * _step);
            dc.DrawRectangle(Pixel.Mid, null, new Rect(x, Top, 1, ActualHeight - Bottom - Top));
            if (!double.IsNaN(v))
            {
                dc.DrawRectangle(Pixel.Surface, null, new Rect(x - 6, y(v) - 6, 12, 12));
                dc.DrawRectangle(Pixel.Ink, null, new Rect(x - 4, y(v) - 4, 8, 8));
            }

            var a = Text(double.IsNaN(v) ? "Not moving" : _format(v), Pixel.Ink, 14);
            var b = Text("at " + (_hover * _step).ToString("0.0#", CultureInfo.InvariantCulture) + " s, " + _referenceName.ToLowerInvariant().Replace("hz", "Hz"), Pixel.Mid, 12);
            double bw = Math.Round(Math.Max(a.Width, b.Width)) + 20, bh = Math.Round(a.Height + b.Height) + 14;
            double bx = Math.Max(0, x + 12 + bw > ActualWidth ? x - 12 - bw : x + 12);
            dc.DrawRectangle(Pixel.Mid, null, new Rect(bx, Top, bw, bh));
            dc.DrawRectangle(Pixel.Page, null, new Rect(bx + 2, Top + 2, bw - 4, bh - 4));
            dc.DrawText(a, new Point(bx + 10, Top + 6));
            dc.DrawText(b, new Point(bx + 10, Top + 7 + a.Height));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_values.Length == 0) return;
            double sec = (e.GetPosition(this).X - Left) / (ActualWidth - Left - Right) * _seconds;
            int i = Math.Max(0, Math.Min(_values.Length - 1, (int)(sec / _step)));
            if (i != _hover) { _hover = i; InvalidateVisual(); }
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            _hover = -1;
            InvalidateVisual();
        }
    }
}

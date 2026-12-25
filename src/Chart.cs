using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace MouseMan
{
    /// <summary>What both charts share: the frame, the tones, the numbers along the side and the tooltip.</summary>
    public abstract class ChartBase : FrameworkElement
    {
        protected const double Left = 62, Right = 8, Top = 10, Bottom = 24;

        protected static readonly Pen Grid = Line(Pixel.Rule, 1, false), Data = Line(Pixel.Tin, 2, false), Reference = Line(Pixel.Mid, 2, true);
        static readonly Typeface Face = new Typeface("Segoe UI");

        protected ChartBase() { RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); }

        static Pen Line(Brush brush, double width, bool dashed)
        {
            var p = new Pen(brush, width) { LineJoin = PenLineJoin.Miter };
            if (dashed) { p.DashStyle = new DashStyle(new double[] { 3, 2 }, 0); p.DashCap = PenLineCap.Flat; }
            p.Freeze();
            return p;
        }

        protected double PlotWidth { get { return ActualWidth - Left - Right; } }
        protected double Floor { get { return ActualHeight - Bottom; } }

        protected FormattedText Text(string s, Brush brush, double size)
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

        /// <summary>Draws the gridlines up to a round number above top, and returns where each value goes.</summary>
        protected Func<double, double> Scale(DrawingContext dc, double top, Func<double, string> format)
        {
            double tick = NiceStep(top), max = Math.Ceiling(top / tick) * tick, plot = Floor - Top;
            Func<double, double> y = v => Math.Round((Top + plot * (1 - v / max)) / 2) * 2;
            for (double v = 0; v <= max + tick / 2; v += tick)
            {
                double gy = y(v) + 0.5;
                dc.DrawLine(Grid, new Point(Left, gy), new Point(ActualWidth - Right, gy));
                var t = Text(format(v), Pixel.Mid, 12);
                dc.DrawText(t, new Point(Left - 8 - t.Width, gy - t.Height / 2));
            }
            return y;
        }

        protected void TimeLabel(DrawingContext dc, string s, double x)
        {
            var t = Text(s, Pixel.Mid, 12);
            dc.DrawText(t, new Point(Math.Min(x - t.Width / 2, ActualWidth - t.Width), Floor + 6));
        }

        protected void Expected(DrawingContext dc, double y, string name)
        {
            dc.DrawLine(Reference, new Point(Left, y), new Point(ActualWidth - Right, y));
        }

        /// <summary>Named on its own patch, so nothing runs through the words.</summary>
        protected void ExpectedName(DrawingContext dc, double y, string text, bool above)
        {
            var name = Text(text, Pixel.Ink, 12);
            double ny = !above && y + 6 + name.Height < Floor ? y + 6 : y - name.Height - 6;
            dc.DrawRectangle(Pixel.Surface, null, new Rect(ActualWidth - Right - name.Width - 10, ny, name.Width + 10, name.Height));
            dc.DrawText(name, new Point(ActualWidth - Right - name.Width - 5, ny));
        }

        protected void Tip(DrawingContext dc, double x, string title, params string[] lines)
        {
            var a = Text(title, Pixel.Ink, 14);
            var rest = Array.ConvertAll(lines, l => Text(l, Pixel.Mid, 12));
            double w = a.Width, h = a.Height + 14;
            foreach (var t in rest) { w = Math.Max(w, t.Width); h += t.Height; }
            w = Math.Round(w) + 20;
            h = Math.Round(h);
            double bx = Math.Max(0, x + 12 + w > ActualWidth ? x - 12 - w : x + 12);
            dc.DrawRectangle(Pixel.Mid, null, new Rect(bx, Top, w, h));
            dc.DrawRectangle(Pixel.Page, null, new Rect(bx + 2, Top + 2, w - 4, h - 4));
            double ty = Top + 6;
            dc.DrawText(a, new Point(bx + 10, ty));
            ty += a.Height + 1;
            foreach (var t in rest) { dc.DrawText(t, new Point(bx + 10, ty)); ty += t.Height; }
        }
    }

    /// <summary>
    /// A stepped line over the length of a run, with a dashed line for what it should be. Clicking it
    /// picks that moment.
    /// </summary>
    public class Chart : ChartBase
    {
        double[] _values = new double[0];
        double _step, _seconds, _reference, _from, _to;
        string _referenceName = "";
        Func<double, string> _format = v => v.ToString(CultureInfo.InvariantCulture);
        int _hover = -1;

        /// <summary>Gives the start and end, in seconds, of the stretch that was clicked.</summary>
        public event Action<double, double> Picked;

        public Chart() { Cursor = Cursors.Hand; }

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

        /// <summary>Marks the stretch that the closer look shows.</summary>
        public void Mark(double from, double to)
        {
            _from = from;
            _to = to;
            InvalidateVisual();
        }

        double X(double sec) { return Math.Round(Left + PlotWidth * sec / _seconds); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // makes the whole area clickable
            if (_values.Length == 0 || w < 150 || h < 60) return;

            if (_to > _from)
            {
                // Wide enough to see, even when the stretch is a few thousandths of a second.
                double mid = X((_from + _to) / 2), half = Math.Max(4, (X(_to) - X(_from)) / 2);
                dc.DrawRectangle(Pixel.Rule, null, new Rect(mid - half, Top, 2 * half, Floor - Top));
                dc.DrawRectangle(Pixel.Ink, null, new Rect(mid - half, Floor + 1, 2 * half, 4));
            }

            double top = _reference;
            foreach (double v in _values) if (!double.IsNaN(v) && v > top) top = v;
            Func<double, double> y = Scale(dc, top * 1.05, _format);
            double every = _seconds <= 12 ? 2 : _seconds <= 35 ? 5 : 10;
            for (double s = 0; s <= _seconds + 0.001; s += every)
                TimeLabel(dc, s.ToString("0", CultureInfo.InvariantCulture) + " s", X(s));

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
            Expected(dc, y(_reference), _referenceName);
            dc.DrawGeometry(null, Data, line);
            ExpectedName(dc, y(_reference), _referenceName, false);

            if (_hover < 0 || _hover >= _values.Length) return;
            double value = _values[_hover], hx = X((_hover + 0.5) * _step);
            dc.DrawRectangle(Pixel.Mid, null, new Rect(hx, Top, 1, Floor - Top));
            if (!double.IsNaN(value))
            {
                dc.DrawRectangle(Pixel.Surface, null, new Rect(hx - 6, y(value) - 6, 12, 12));
                dc.DrawRectangle(Pixel.Ink, null, new Rect(hx - 4, y(value) - 4, 8, 8));
            }
            Tip(dc, hx, double.IsNaN(value) ? "Not moving" : _format(value),
                "at " + (_hover * _step).ToString("0.0#", CultureInfo.InvariantCulture) + " s", "Click for a closer look");
        }

        int At(Point p)
        {
            return Math.Max(0, Math.Min(_values.Length - 1, (int)((p.X - Left) / PlotWidth * _seconds / _step)));
        }

        protected override void OnMouseMove(MouseEventArgs e) { Hover(e.GetPosition(this)); }

        public void Hover(Point p)
        {
            if (_values.Length == 0) return;
            int i = At(p);
            if (i != _hover) { _hover = i; InvalidateVisual(); }
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            _hover = -1;
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { Pick(e.GetPosition(this)); }

        public void Pick(Point p)
        {
            if (_values.Length == 0 || Picked == null) return;
            int i = At(p);
            Picked(i * _step, (i + 1) * _step);
        }
    }

    /// <summary>
    /// Every single report in a short stretch, as a bar as tall as the wait before it. Reports that
    /// never came are hollow squares.
    /// </summary>
    public class ReportChart : ChartBase
    {
        RunData _run;
        RunResult _result;
        double _from, _to;
        int _first, _end;               // reports in the stretch: first, and one past the last
        int _hover = -1;

        public void Show(RunData run, RunResult result, double fromSec, double toSec)
        {
            _run = run;
            _result = result;
            _from = fromSec * 1e6;
            _to = toSec * 1e6;
            _first = Analyzer.FirstAt(run.T, _from);
            _end = Analyzer.FirstAt(run.T, _to);
            _hover = -1;
            InvalidateVisual();
        }

        double X(double us) { return Math.Round(Left + PlotWidth * (us - _from) / (_to - _from)); }

        static string Ms(double ms) { return ms.ToString("0.###", CultureInfo.InvariantCulture) + " ms"; }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            if (_run == null || w < 150 || h < 60) return;

            double slot = _result.SlotUs, top = 2.5 * slot;
            for (int i = _first; i < _end; i++) if (Bar(i)) top = Math.Max(top, Wait(i) * 1.05);
            Func<double, double> y = Scale(dc, top / 1000, Ms);
            double floor = y(0), width = Math.Max(2, Math.Min(6, Math.Floor(PlotWidth * slot / (_to - _from)) - 2));

            for (int k = 0; k <= 4; k++)
            {
                double at = _from + (_to - _from) * k / 4;
                TimeLabel(dc, (at / 1e6).ToString("0.000", CultureInfo.InvariantCulture) + " s", X(at));
            }

            // The ones that matter go on top when bars are packed close together.
            for (int pass = 0; pass < 2; pass++)
            for (int i = _first; i < Math.Min(_end + 1, _run.T.Length); i++)
            {
                // The report after the stretch can still have missing ones inside it.
                for (int k = 1; pass == 1 && i > 0 && k <= _result.LostBefore[i]; k++)
                {
                    double at = _run.T[i - 1] + k * slot;
                    if (at < _from || at >= _to) continue;
                    dc.DrawRectangle(Pixel.Mid, null, new Rect(X(at) - width / 2, floor - width, width, width));
                    if (width > 4) dc.DrawRectangle(Pixel.Surface, null, new Rect(X(at) - width / 2 + 1, floor - width + 1, width - 2, width - 2));
                }
                if (i >= _end) break;
                Wait kind = _result.Waits[i];
                bool stands = kind == MouseMan.Wait.Late || kind == MouseMan.Wait.Freeze;
                if ((stands || i == _hover) != (pass == 1)) continue;
                double by = Bar(i) ? Math.Min(y(Wait(i) / 1000), floor - 2) : floor - 4;
                dc.DrawRectangle(i == _hover || stands ? Pixel.Ink : Bar(i) ? Pixel.Mid : Pixel.Rule, null,
                    new Rect(X(_run.T[i]) - width / 2, by, width, floor - by));
            }

            Expected(dc, y(slot / 1000), "");
            ExpectedName(dc, y(slot / 1000), "Expected " + Ms(slot / 1000), true);

            if (_hover < _first || _hover >= _end) return;
            int n = _hover, lost = _result.LostBefore[n];
            double moved = Math.Sqrt((double)_run.Dx[n] * _run.Dx[n] + (double)_run.Dy[n] * _run.Dy[n]);
            Tip(dc, X(_run.T[n]), n == 0 ? "First report" : Bar(n) ? Ms(Wait(n) / 1000) + " wait" : "After a pause",
                Describe(_result.Waits[n]) + (lost == 0 ? "" : ", " + Analyzer.Num(lost) + " missing before it"),
                "Report " + Analyzer.Num(n + 1) + " at " + (_run.T[n] / 1e6).ToString("0.0000", CultureInfo.InvariantCulture) + " s",
                "Moved " + moved.ToString("0.#", CultureInfo.InvariantCulture) + " counts");
        }

        double Wait(int i) { return i == 0 ? 0 : _run.T[i] - _run.T[i - 1]; }

        /// <summary>Whether the wait says something about the mouse, and not about the hand.</summary>
        bool Bar(int i) { return _result.Waits[i] != MouseMan.Wait.None && _result.Waits[i] != MouseMan.Wait.Paused; }

        static string Describe(Wait w)
        {
            switch (w)
            {
                case MouseMan.Wait.OnTime: return "On time";
                case MouseMan.Wait.Early: return "Early, close behind the one before";
                case MouseMan.Wait.Late: return "Late";
                case MouseMan.Wait.Freeze: return "Late, after a freeze";
                case MouseMan.Wait.TooSlow: return "Moving too slowly to judge";
                default: return "Not counted";
            }
        }

        protected override void OnMouseMove(MouseEventArgs e) { Hover(e.GetPosition(this)); }

        public void Hover(Point p)
        {
            if (_run == null || _end <= _first) return;
            double us = _from + (p.X - Left) / PlotWidth * (_to - _from);
            int i = Math.Max(_first, Math.Min(_end - 1, Analyzer.FirstAt(_run.T, us)));
            if (i > _first && us - _run.T[i - 1] < _run.T[i] - us) i--;     // whichever is nearer
            if (i != _hover) { _hover = i; InvalidateVisual(); }
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            _hover = -1;
            InvalidateVisual();
        }
    }

    /// <summary>How often each length of wait came up: one narrow peak is a regular mouse.</summary>
    public class SpreadChart : ChartBase
    {
        double[] _pct = new double[0];
        double _slotMs;
        int _hover = -1;

        /// <param name="pct">The share of waits that were 0, 0.1, 0.2 ... times the expected one.</param>
        public void Show(double[] pct, double slotMs)
        {
            _pct = pct;
            _slotMs = slotMs;
            _hover = -1;
            InvalidateVisual();
        }

        static string Percent(double v) { return v.ToString("0.#", CultureInfo.InvariantCulture) + "%"; }
        string Ms(double beats) { return (beats * _slotMs).ToString("0.###", CultureInfo.InvariantCulture) + " ms"; }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            if (_pct.Length == 0 || w < 150 || h < 60) return;

            double top = 1, step = PlotWidth / _pct.Length;
            foreach (double v in _pct) top = Math.Max(top, v);
            Func<double, double> y = Scale(dc, top, Percent);
            for (int k = 0; k < _pct.Length; k++)
            {
                double x = Math.Round(Left + k * step) + 1, width = Math.Max(2, Math.Round(step) - 2);
                if (k % 10 == 0) TimeLabel(dc, Ms(k / 10.0) + (k == _pct.Length - 1 ? "+" : ""), x + width / 2);
                if (_pct[k] <= 0) continue;
                double by = Math.Min(y(_pct[k]), y(0) - 2);     // the rarest waits still show
                dc.DrawRectangle(k == _hover ? Pixel.Ink : Pixel.Tin, null, new Rect(x, by, width, y(0) - by));
            }
            if (_hover < 0) return;
            bool last = _hover == _pct.Length - 1;
            Tip(dc, Left + (_hover + 0.5) * step, _pct[_hover] > 0 && _pct[_hover] < 0.01 ? "<0.01%" : _pct[_hover].ToString("0.##", CultureInfo.InvariantCulture) + "% of waits",
                last ? Ms(2.95) + " or longer" : Ms(Math.Max(0, _hover - 0.5) / 10) + " to " + Ms((_hover + 0.5) / 10));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_pct.Length == 0) return;
            int i = Math.Max(0, Math.Min(_pct.Length - 1, (int)((e.GetPosition(this).X - Left) / PlotWidth * _pct.Length)));
            if (i != _hover) { _hover = i; InvalidateVisual(); }
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            _hover = -1;
            InvalidateVisual();
        }
    }

    /// <summary>The score of each test as a block on a line from 0 to 10. The tall mark is the middle one.</summary>
    public class ScoreStrip : FrameworkElement
    {
        readonly double[] _scores;
        readonly double _middle;

        public ScoreStrip(double[] scores, double middle)
        {
            _scores = scores;
            _middle = middle;
            Height = 24;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double u = Pixel.Snap(this, 2), w = ActualWidth - 4 * u, line = Math.Round(ActualHeight / 2 / u) * u;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            if (w <= 0) return;
            Func<double, double> x = v => Math.Round((2 * u + w * v / 10) / u) * u;
            dc.DrawRectangle(Pixel.Rule, null, new Rect(x(0), line, x(10) - x(0), u));
            foreach (double limit in new[] { 0.0, 4, 7, 9, 10 })       // where one verdict turns into the next
                dc.DrawRectangle(Pixel.Rule, null, new Rect(x(limit), line - 2 * u, u, 5 * u));
            foreach (double s in _scores)
            {
                dc.DrawRectangle(Pixel.Surface, null, new Rect(x(s) - 2 * u, line - 2 * u, 5 * u, 5 * u));
                dc.DrawRectangle(Pixel.ForScore(s), null, new Rect(x(s) - u, line - u, 3 * u, 3 * u));
            }
            dc.DrawRectangle(Pixel.Ink, null, new Rect(x(_middle), line - 5 * u, u, 11 * u));
        }
    }
}

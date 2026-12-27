using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MouseMan
{
    /// <summary>The Review page: one mouse at a time, with everything that was ever measured on it.</summary>
    public partial class MainScreen
    {
        readonly SpreadChart _reviewSpread = new SpreadChart();
        readonly WaitCloud _reviewWaits = new WaitCloud();
        readonly Chart _reviewRate = new Chart { Cursor = null };
        readonly PathChart _reviewPath = new PathChart();
        ReviewLoader _loader;
        List<MouseReview> _mice = new List<MouseReview>();
        MouseReview _shown;
        int _asked;                     // only the latest request may fill the page

        void SetUpReview()
        {
            _loader = new ReviewLoader(_store);
            Get<Border>("ReviewSpread").Child = _reviewSpread;
            Get<Border>("ReviewWaits").Child = _reviewWaits;
            Get<Border>("ReviewRate").Child = _reviewRate;
            Get<Border>("ReviewPath").Child = _reviewPath;
            Get<Button>("CopyReview").Click += delegate { CopyReview(); };
            Get<Button>("SaveReview").Click += delegate { SaveReview(); };
        }

        /// <summary>Reads the tests on another thread, since a long history takes a while.</summary>
        void RefreshReview()
        {
            int ticket = ++_asked;
            if (_mice.Count == 0) ReviewMessage("Reading your tests...");
            Task.Factory.StartNew(() => _loader.Load()).ContinueWith(t => Window.Dispatcher.BeginInvoke(new Action(() =>
            {
                Exception e = t.Exception == null ? null : t.Exception.GetBaseException();
                if (ticket != _asked) return;
                if (e == null) ShowReviews(t.Result);
                else ReviewMessage("Your tests could not be read: " + e.Message);
            })));
        }

        void ReviewMessage(string text)
        {
            Get<TextBlock>("ReviewEmpty").Text = text;
            Get<FrameworkElement>("ReviewEmptyBox").Visibility = Visibility.Visible;
            Get<FrameworkElement>("ReviewBody").Visibility = Visibility.Collapsed;
        }

        public void ShowReviews(List<MouseReview> mice)
        {
            _mice = mice;
            if (mice.Count == 0) { ReviewMessage("Nothing to review yet. Finish a polling test, or check the buttons or the wheel."); return; }
            Get<FrameworkElement>("ReviewEmptyBox").Visibility = Visibility.Collapsed;
            Get<FrameworkElement>("ReviewBody").Visibility = Visibility.Visible;

            MouseReview open = _shown == null ? null : mice.Find(m => m.Name == _shown.Name);
            Get<FrameworkElement>("MiceBox").Visibility = mice.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            var list = Get<Panel>("Mice");
            list.Children.Clear();
            double[] wide = { 0, 70, 100, 90, 100, 100, 100, 100 };
            Cells(list, wide, true, "Mouse", "Score", "Best rate", "On time", "1% low", "Buttons", "Wheel", "Certainty");
            foreach (MouseReview m in mice.OrderByDescending(x => x.Score))
            {
                MouseReview one = m;
                RateReview b = m.Best;
                Part clicks = m.Parts.Find(p => p.Name == "Buttons"), wheel = m.Parts.Find(p => p.Name == "Wheel");
                Grid row = Cells(null, wide, false, m.Name, Analyzer.Ten(m.Score), b == null ? "–" : Reviewer.Hz(b.RateHz), b == null ? "–" : Analyzer.Pct(b.OnTimePct),
                    b == null ? "–" : Reviewer.Hz(b.LowHz), clicks == null ? "–" : clicks.Figure, wheel == null ? "–" : wheel.Figure, m.Trust);
                var pick = new RadioButton { Content = row, GroupName = "Mouse", Style = (Style)Window.FindResource("RowOption"), IsChecked = m == (open ?? mice[0]) };
                System.Windows.Automation.AutomationProperties.SetName(pick, m.Name);
                pick.Checked += delegate { ShowReview(one); };
                list.Children.Add(pick);
            }
            ShowReview(open ?? mice[0]);
        }

        public void ShowReview(MouseReview m)
        {
            _shown = m;
            ReviewSays("");
            Get<TextBlock>("ReviewName").Text = m.Name;
            int clicks = m.Buttons.Sum(p => p.Count), steps = m.Wheel == null ? 0 : m.Wheel.Count;
            Get<TextBlock>("ReviewBasis").Text = Analyzer.Num(m.Tests) + (m.Tests == 1 ? " polling test, " : " polling tests, ")
                + m.MovingSec.ToString("0", CultureInfo.InvariantCulture) + " s of movement, " + Analyzer.Num(clicks) + " clicks, "
                + Analyzer.Num(steps) + " wheel steps. Latest on " + m.Latest.ToString("d MMM yyyy") + ".";

            Verdict verdict = Analyzer.VerdictFor(m.Score);
            Get<PixelGauge>("ReviewDial").Value = m.Score / 10;
            Get<PixelText>("ReviewScore").Text = Analyzer.Ten(m.Score);
            Get<TextBlock>("ReviewScoreNote").Text = verdict + (m.Parts.Count > 1 && m.Score < 10 ? ", held back by " + m.Weakest.Name.ToLowerInvariant() : "");
            Get<Mascot>("ReviewFace").Pour(m.Score);
            int tests = m.Best == null ? 0 : m.Best.Tests.Count;
            Get<PixelGauge>("TrustDial").Value = (double)tests / Reviewer.PlentyOfTests;
            Get<PixelText>("TrustFigure").Text = tests.ToString();
            Get<TextBlock>("TrustUnit").Text = tests == 1 ? "test" : "tests";
            Get<TextBlock>("TrustNote").Text = m.Trust + ". " + m.TrustNote;

            var parts = Get<Panel>("ReviewParts");
            parts.Children.Clear();
            foreach (Part p in m.Parts) PartRow(parts, p, p == m.Weakest && m.Parts.Count > 1 && m.Score < 10);
            foreach (string name in new[] { "Polling", "Buttons", "Wheel" })
                if (!m.Parts.Exists(p => p.Name == name)) PartRow(parts, new Part { Name = name, Note = "Not tested.", Figure = "" }, false);

            Get<PixelText>("FinalScore").Text = Analyzer.Ten(m.Score);
            Get<TextBlock>("FinalVerdict").Text = Reviewer.VerdictLine(m);
            Get<TextBlock>("FinalCertainty").Text = Reviewer.CertaintyLine(m);
            foreach (bool good in new[] { true, false })
            {
                List<string> some = m.Findings.FindAll(f => f.Good == good).ConvertAll(f => f.Text);
                Lines(good ? "ReviewGood" : "ReviewWeak", some.Count > 0 ? some : new List<string> { good ? "Nothing yet." : "Nothing found." });
            }
            Lines("ReviewToDo", m.ToDo);
            Get<FrameworkElement>("ReviewToDoBox").Visibility = m.ToDo.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            Get<FrameworkElement>("ReviewPolling").Visibility = m.Best == null ? Visibility.Collapsed : Visibility.Visible;
            if (m.Best != null)
            {
                var rates = Get<Panel>("ReviewRates");
                rates.Children.Clear();
                double[] wide = { 86, 50, 0, 56, 96, 80, 80, 92, 76 };
                Cells(rates, wide, true, "Rate", "Tests", "Each test, from 0 to 10", "Score", "Range", "Arrived", "On time", "1% low", "Freezes");
                foreach (RateReview r in m.Rates)
                {
                    Grid row = Cells(rates, wide, false, Reviewer.Hz(r.RateHz), r.Tests.Count.ToString(), "", Analyzer.Ten(r.Score), Reviewer.Range(r), Analyzer.Pct(r.DeliveredPct),
                        Analyzer.Pct(r.OnTimePct), Reviewer.Hz(r.LowHz), Analyzer.Num(r.Freezes));
                    var strip = new ScoreStrip(r.Tests.Select(t => t.Result.Score).ToArray(), r.Score)
                    {
                        Margin = new Thickness(0, 0, 16, 0),
                        ToolTip = string.Join("\n", r.Tests.Select(t => t.When.ToString("d MMM yyyy, HH:mm") + ": " + Analyzer.Ten(t.Result.Score)).ToArray())
                    };
                    Grid.SetColumn(strip, 2);
                    row.Children.Add(strip);
                }
                var waits = Get<Panel>("ReviewWaitTable");
                waits.Children.Clear();
                double[] even = { 86, 0, 0, 0, 0, 0, 0, 0, 0 };
                Cells(waits, even, true, Reviewer.WaitColumns);
                foreach (RateReview r in m.Rates) Cells(waits, even, false, Reviewer.WaitCells(r));

                string at = "At " + Reviewer.Hz(m.Best.RateHz) + ". ";
                Get<FrameworkElement>("ReviewGraphs").Visibility = m.Recording == null ? Visibility.Collapsed : Visibility.Visible;
                if (m.Recording != null) ShowRecording(m.Recording, at);
                Get<TextBlock>("ReviewSpreadNote").Text = at + "Expected wait " + Ms(1000.0 / m.Best.RateHz) + ".";
                _reviewSpread.Show(m.Best.SpreadPct, 1000.0 / m.Best.RateHz);
                Get<TextBlock>("ReviewSpeedsNote").Text = at + "Reports on time.";
                SpeedRows(Get<Panel>("ReviewSpeeds"), m.Best.Speeds);
            }

            var faults = Get<Panel>("ReviewFaults");
            faults.Children.Clear();
            List<PartReview> checks = m.Wheel == null ? m.Buttons : m.Buttons.Concat(new[] { m.Wheel }).ToList();
            Get<FrameworkElement>("ReviewChecks").Visibility = checks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            double[] cols = { 0, 110, 110, 150, 170 };
            Cells(faults, cols, true, "Part", "Tried", "Faults", "Usual click", "Real fault rate");
            foreach (PartReview p in checks)
                Cells(faults, cols, false, p.Part, Analyzer.Num(p.Count), Analyzer.Num(p.Faults), double.IsNaN(p.HoldMs) ? "–" : p.HoldMs.ToString("0", CultureInfo.InvariantCulture) + " ms held", Reviewer.AtMost(p));
        }

        /// <summary>The graphs of one test: every wait, the rate, and a second of the path around the longest wait.</summary>
        void ShowRecording(Recording one, string at)
        {
            RunResult r = one.Result;
            double cap = _reviewWaits.Show(one.Run, r);
            Get<TextBlock>("ReviewWaitsNote").Text = at + "Test of " + one.Run.When.ToString("d MMM yyyy, HH:mm") + ", score " + Analyzer.Ten(r.Score)
                + ". Large blocks are late reports." + (r.LongestGapMs > cap ? " Waits over " + Ms(cap) + " are drawn at " + Ms(cap) + "." : "");
            _reviewRate.Show(r.BucketRate, r.BucketSec, r.RateHz, "Expected " + Reviewer.Hz(r.RateHz), v => Analyzer.Num(v));
            Get<TextBlock>("ReviewRateNote").Text = "Same test. Reports per second.";
            Moment second = Analyzer.Look(one.Run, r, Analyzer.Around(one.Run, r, 0, one.Run.DurationSec, 100).FocusSec - 0.5, 1);
            _reviewPath.Show(one.Run, r, second.FromSec, second.ToSec);
            Get<TextBlock>("ReviewPathNote").Text = "Same test, " + Sec(second.FromSec, 1) + " to " + Sec(second.ToSec, 1) + ", around the longest wait.";
        }

        void Lines(string panel, List<string> lines)
        {
            var into = Get<Panel>(panel);
            into.Children.Clear();
            foreach (string l in lines)
                into.Children.Add(new TextBlock { Text = l, Style = (Style)Window.FindResource("Body"), Margin = new Thickness(0, 0, 0, 6) });
        }

        /// <summary>A line of a table. A width of 0 takes what is left.</summary>
        Grid Cells(Panel into, double[] widths, bool head, params string[] texts)
        {
            var row = new Grid { MinHeight = head ? 28 : 40 };
            for (int i = 0; i < widths.Length; i++)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = widths[i] == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(widths[i]) });
                var t = new TextBlock { Text = texts[i], FontSize = head ? 13 : 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 8, 0) };
                if (head) t.Foreground = Pixel.Mid;
                Grid.SetColumn(t, i);
                row.Children.Add(t);
            }
            if (into != null) into.Children.Add(row);
            return row;
        }

        void SpeedRows(Panel into, Band[] speeds)
        {
            into.Children.Clear();
            string[] names = { "Slowest third", "Middle third", "Fastest third" };
            for (int i = 0; i < 3; i++)
            {
                var row = new Grid { MinHeight = 36 };
                foreach (double w in new[] { 116.0, 0, 84 })
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
                bool any = speeds[i].Counted > 0;
                var cells = new FrameworkElement[]
                {
                    new TextBlock { Text = names[i] },
                    new PixelBar { Value = speeds[i].OnTimePct / 100 },
                    new PixelText { Text = any ? Analyzer.Pct(speeds[i].OnTimePct) : "-", Size = 2, HorizontalAlignment = HorizontalAlignment.Right }
                };
                for (int k = 0; k < 3; k++)
                {
                    cells[k].VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(cells[k], k);
                    row.Children.Add(cells[k]);
                }
                into.Children.Add(row);
            }
        }

        void ReviewSays(string text) { Get<TextBlock>("ReviewSaid").Text = text; }

        void CopyReview()
        {
            try
            {
                Clipboard.SetText(Reviewer.AsText(_shown));
                ReviewSays("Copied.");
            }
            catch (ExternalException) { ReviewSays("Another program is using the clipboard. Try again."); }
        }

        void SaveReview()
        {
            string name = _shown.Name;
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
            var ask = new Microsoft.Win32.SaveFileDialog { FileName = name.Trim() + " review.png", Filter = "PNG picture|*.png", OverwritePrompt = false, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
            if (ask.ShowDialog(Window) != true) return;
            List<PngBitmapEncoder> pictures = ReviewPictures();
            List<string> paths = PicturePaths(ask.FileName, pictures.Count);
            string[] there = paths.Where(File.Exists).Select(Path.GetFileName).ToArray();
            if (there.Length > 0 && MessageBox.Show(Window, "Replace " + string.Join(" and ", there) + "?", "MouseMan", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try
            {
                for (int i = 0; i < paths.Count; i++)
                    using (var f = File.Create(paths[i])) pictures[i].Save(f);
                ReviewSays("Saved " + string.Join(" and ", paths.Select(Path.GetFileName).ToArray()) + ".");
            }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                ReviewSays("The pictures could not be saved: " + e.Message);
            }
        }

        /// <summary>One picture keeps the chosen name. Several get a number behind it, in the order to post them.</summary>
        public static List<string> PicturePaths(string chosen, int count)
        {
            if (count == 1) return new List<string> { chosen };
            string start = Path.Combine(Path.GetDirectoryName(chosen), Path.GetFileNameWithoutExtension(chosen));
            return Enumerable.Range(1, count).Select(i => start + " " + i + ".png").ToList();
        }

        /// <summary>
        /// The review as pictures for a post: the verdict and the figures, then the graphs. X shows two pictures
        /// side by side at 7:8 and crops the rest, so both have that shape, whatever the size of the window.
        /// </summary>
        public List<PngBitmapEncoder> ReviewPictures()
        {
            const double Wide = 1008, Edge = 24, Gap = 12;
            var card = Get<FrameworkElement>("ReviewCard");
            // Laid out by hand, because the page would cut off what sticks out of a narrow window.
            card.Measure(new Size(Wide, double.PositiveInfinity));
            card.Arrange(new Rect(0, 0, Wide, card.DesiredSize.Height));
            try
            {
                var pages = new List<string[]> { new[] { "CardTitle", "CardScores", "CardFinal", "CardRates", "CardWaits", "CardFoot" } };
                if (_shown.Best == null) pages[0] = new[] { "CardTitle", "CardScores", "CardFinal", "ReviewChecks", "CardFoot" };
                else pages.Add(new[] { "CardTitle", "ReviewGraphs", "CardSpread", "ReviewChecks", "CardFoot" });

                List<List<Rect>> cuts = pages.ConvertAll(page => page.Select(n => Get<FrameworkElement>(n)).Where(e => e.Visibility == Visibility.Visible)
                    .Select(e => e.TransformToAncestor(card).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight))).ToList());
                double high = cuts.Max(c => c.Sum(r => r.Height) + Gap * (c.Count - 1)) + 2 * Edge;
                double w = Math.Max(cuts.Max(c => c.Max(r => r.Width)) + 2 * Edge, high * 7 / 8), h = w * 8 / 7;
                return cuts.ConvertAll(c => Picture(card, c, w, h, Gap));
            }
            finally
            {
                card.InvalidateMeasure();
                ((UIElement)VisualTreeHelper.GetParent(card)).InvalidateMeasure();
                card.UpdateLayout();
            }
        }

        /// <summary>Stacks parts of the card in the middle of a picture, at twice the size so it stays sharp.</summary>
        static PngBitmapEncoder Picture(FrameworkElement card, List<Rect> cuts, double w, double h, double gap)
        {
            var v = new DrawingVisual();
            using (DrawingContext dc = v.RenderOpen())
            {
                dc.DrawRectangle(Pixel.Page, null, new Rect(0, 0, w, h));
                double x = Math.Round((w - cuts.Max(r => r.Width)) / 2), y = Math.Round((h - cuts.Sum(r => r.Height) - gap * (cuts.Count - 1)) / 2);
                foreach (Rect r in cuts)
                {
                    var part = new VisualBrush(card) { Viewbox = new Rect(r.X / card.ActualWidth, r.Y / card.ActualHeight, r.Width / card.ActualWidth, r.Height / card.ActualHeight) };
                    dc.DrawRectangle(part, null, new Rect(x, y, r.Width, r.Height));
                    y += r.Height + gap;
                }
            }
            var bmp = new RenderTargetBitmap((int)Math.Round(2 * w), (int)Math.Round(2 * h), 192, 192, PixelFormats.Pbgra32);
            bmp.Render(v);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            return png;
        }
    }
}

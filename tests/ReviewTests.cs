using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MouseMan
{
    /// <summary>Saved files that went bad, other countries' number formats, the limits of each verdict, and the Review page itself.</summary>
    static partial class Tests
    {
        /// <summary>Gives the action an empty folder for saved tests, and removes it afterwards.</summary>
        static void InFolder(Action<string, Store> action)
        {
            string dir = Path.Combine(Path.GetTempPath(), "mouseman-review-" + Guid.NewGuid().ToString("N"));
            try { action(dir, new Store(dir)); }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        static string Try(Func<string> action)
        {
            try { return action(); }
            catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
        }

        /// <summary>One bad file must never take the good ones down with it.</summary>
        static void Damaged()
        {
            Console.WriteLine();
            Console.WriteLine("Damaged files");
            Func<int, string, string> row = (i, end) => (i * 1000).ToString(CultureInfo.InvariantCulture) + end;
            string[] head = { "# when=2026-01-02T15:04:00", "# device=Bad", "# duration_s=10", "# expected_hz=0", "time_us,dx,dy" };
            string[] rows = Enumerable.Range(0, 5000).Select(i => row(i, ",10,0")).ToArray();
            var bad = new Dictionary<string, string[]>
            {
                { "an empty file", new string[0] },
                { "a file that stops in the middle of a line", head.Concat(rows).Concat(new[] { "5000000,1" }).ToArray() },
                { "a file that stops in the middle of a number", head.Concat(rows).Concat(new[] { "5000000,10,-" }).ToArray() },
                { "a number that is far too large", head.Concat(rows).Concat(new[] { "5000000,99999999999,0" }).ToArray() },
                { "a file without its length", head.Where(l => !l.StartsWith("# duration")).Concat(rows).ToArray() },
                { "a date that does not exist", new[] { "# when=2026-13-45T99:00:00" }.Concat(head.Skip(1)).Concat(rows).ToArray() },
                { "reports that all came at the same time", head.Concat(rows.Select(r => "7,10,0")).ToArray() },
                { "times that run backwards", head.Concat(rows.Reverse()).ToArray() },
                { "a check with words for numbers", new[] { "# checked=2026-01-02T15:04:00", "# kind=buttons", "# device=Bad", "part,count,faults,typical_hold_ms", "Left,many,0," } },
            };
            foreach (var one in bad)
                InFolder((dir, store) =>
                {
                    RunData good = new Fake().Make();
                    good.Device = "Good";
                    store.Save(good, Analyzer.Analyze(good));
                    File.WriteAllLines(Path.Combine(dir, "bad.csv"), one.Value);
                    string got = Try(() => new MainScreen(store) == null || !store.List().Exists(r => r.Device == "Good") ? "not listed" : "fine");
                    Check(one.Key + " does not stop the app or the history", got == "fine", got);
                    got = Try(() => new ReviewLoader(store).Load().Exists(m => m.Name == "Good" && m.Best != null) ? "fine" : "not reviewed");
                    Check(one.Key + " does not stop the review", got == "fine", got);
                });

            InFolder((dir, store) =>
            {
                RunData run = new Fake().Make();
                string path = store.Save(run, Analyzer.Analyze(run));
                File.AppendAllText(path, "5000000,99999999999,0");
                var s = new MainScreen(store);
                var runs = (ListView)s.Window.FindName("Runs");
                runs.SelectedIndex = 0;
                string got = Try(() =>
                {
                    runs.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent });
                    return ((TextBlock)s.Window.FindName("Message")).Text;
                });
                Check("clicking a damaged test in the history says so", got.StartsWith("That run could not be opened"), got);
            });

            InFolder((dir, store) =>
            {
                RunData run = new Fake().Make();
                run.Device = "Busy";
                string path = store.Save(run, Analyzer.Analyze(run));
                using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    string got = Try(() => store.List().Count + " " + new ReviewLoader(store).Load().Count);
                    Check("a file that another program holds open is skipped", got == "0 0", got);
                }
                Check("and is back once it is let go", store.List().Count == 1 && new ReviewLoader(store).Load().Count == 1, "");
            });
        }

        /// <summary>In much of the world 1.5 is written 1,5, which must not end up in files or in the review text.</summary>
        static void Countries()
        {
            Console.WriteLine();
            Console.WriteLine("Other countries");
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            Func<string> all = () =>
            {
                string text = "";
                InFolder((dir, store) =>
                {
                    RunData run = new Fake { JitterUs = 200, Drop = (i, us) => i % 70 == 0 }.Make();
                    run.Device = "Traveller";
                    run.When = new DateTime(2026, 1, 2, 15, 4, 5);
                    string path = store.Save(run, Analyzer.Analyze(run));
                    var c = new CheckRecord { Kind = "buttons", Device = "Traveller", When = run.When };
                    c.Lines.Add(new CheckLine { Part = "Left", Count = 1200, Faults = 1, HoldMs = 80.5 });
                    store.SaveCheck(c);
                    List<MouseReview> mice = new ReviewLoader(store).Load();
                    text = Path.GetFileName(path) + File.ReadAllText(path) + File.ReadAllText(c.Path) + Reviewer.AsText(mice[0]);
                });
                return text;
            };
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                string want = all();
                foreach (string name in new[] { "de-DE", "fr-FR", "tr-TR", "ar-SA", "th-TH" })
                {
                    Thread.CurrentThread.CurrentCulture = new CultureInfo(name);
                    string got = Try(all);
                    Check("files and review text are the same on a " + name + " PC", got == want, got.Length + " characters, not " + want.Length);
                }
            }
            finally { Thread.CurrentThread.CurrentCulture = before; }
        }

        /// <summary>The limits in the README.</summary>
        static void Limits()
        {
            Console.WriteLine();
            Console.WriteLine("Limits");
            Func<double, double, bool> near = (a, b) => Math.Abs(a - b) < 1e-9;
            Check("delivery: 99.9, 99 and 95% earn a 9, 7 and 4", near(Analyzer.DeliveryGrade(99.9), 9) && near(Analyzer.DeliveryGrade(99), 7) && near(Analyzer.DeliveryGrade(95), 4), "");
            Check("timing: 99, 95 and 85% earn a 9, 7 and 4", near(Analyzer.TimingGrade(99), 9) && near(Analyzer.TimingGrade(95), 7) && near(Analyzer.TimingGrade(85), 4), "");
            Check("a grade stays between 0 and 10", Analyzer.DeliveryGrade(0) == 0 && Analyzer.DeliveryGrade(100) == 10 && Analyzer.TimingGrade(0) == 0, "");
            Check("each verdict starts at its limit", Analyzer.VerdictFor(9) == Verdict.Steady && Analyzer.VerdictFor(8.99) == Verdict.Good && Analyzer.VerdictFor(7) == Verdict.Good
                && Analyzer.VerdictFor(6.99) == Verdict.Uneven && Analyzer.VerdictFor(4) == Verdict.Uneven && Analyzer.VerdictFor(3.99) == Verdict.Unreliable, "");

            Func<int, MouseReview> after = n => Reviewer.Build(Enumerable.Range(0, n).Select(i => Tested("Mouse", "", i, new Fake())).ToList(), new List<CheckRecord>())[0];
            string[] trust = { "", "First look", "Early", "Fair", "Fair", "Solid" };
            for (int n = 1; n <= 5; n++)
            {
                MouseReview m = after(n);
                Check(n + (n == 1 ? " test" : " tests") + " that agree: " + trust[n].ToLowerInvariant(), m.Trust == trust[n], m.Trust);
                Check("and " + (n < 5 ? 5 - n + " more to do" : "nothing more to do"), m.ToDo.Exists(t => t.StartsWith("Run ")) == n < 5 && (n == 5 || m.ToDo[0].StartsWith("Run " + (5 - n) + " more polling ")), m.ToDo[0]);
            }

            Func<int, double, List<TestRecord>> at = (hz, loss) => Enumerable.Range(0, 3).Select(i =>
            {
                var rnd = new Random(i);
                return Tested("Mouse", "", i, new Fake { Hz = hz, JitterUs = 10000.0 / hz, Drop = (k, us) => rnd.NextDouble() < loss });
            }).ToList();
            MouseReview two = Reviewer.Build(at(1000, 0).Concat(at(4000, 0)).ToList(), new List<CheckRecord>())[0];
            Check("of two rates that score the same, the faster one is best", two.Best.RateHz == 4000, two.Best.RateHz.ToString());
            two = Reviewer.Build(at(1000, 0).Concat(at(4000, 0.03)).ToList(), new List<CheckRecord>())[0];
            Check("a faster rate that scores worse is not best, and is a weak point", two.Best.RateHz == 1000 && two.Findings.Exists(f => !f.Good && f.Text.StartsWith("4,000 Hz scores ")), two.Best.RateHz.ToString());
            Check("the best rate itself has only good points", two.Findings.Count(f => !f.Good) == 1, string.Join(" ", two.Findings.Where(f => !f.Good).Select(f => f.Text).ToArray()));
        }

        static void Lay(FrameworkElement what, double width)
        {
            what.Measure(new Size(width, 900));
            what.Arrange(new Rect(0, 0, width, 900));
            what.UpdateLayout();
        }

        /// <summary>Draws an element off screen and counts its pixels in exactly this colour.</summary>
        static int Inked(FrameworkElement what, double width, double height, Brush colour)
        {
            what.Measure(new Size(width, height));
            what.Arrange(new Rect(0, 0, width, height));
            what.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(what);
            var px = new byte[bmp.PixelWidth * bmp.PixelHeight * 4];
            bmp.CopyPixels(px, bmp.PixelWidth * 4, 0);
            Color c = Colour(colour);
            int n = 0;
            for (int i = 0; i < px.Length; i += 4) if (px[i] == c.B && px[i + 1] == c.G && px[i + 2] == c.R && px[i + 3] == 255) n++;
            return n;
        }

        static void ReviewPages()
        {
            Console.WriteLine();
            Console.WriteLine("Review page");
            Func<Fake, RunData> make = f => f.Make();
            RunData perfect = make(new Fake { JitterUs = 0 }), oneLost = make(new Fake { JitterUs = 0, Drop = (i, us) => i == 3000 }),
                frozen = make(new Fake { JitterUs = 0, Drop = (i, us) => us > 6e6 && us < 6.15e6 });
            Func<RunData, int> cloud = run => { var c = new WaitCloud(); c.Show(run, Analyzer.Analyze(run)); return Inked(c, 900, 220, Pixel.Lit); };
            Check("every report: a perfect mouse has no late blocks", cloud(perfect) == 0, cloud(perfect).ToString());
            Check("every report: one late report is one block", cloud(oneLost) == 36, cloud(oneLost).ToString());
            Check("every report: a freeze stays inside the graph", cloud(frozen) == 36, cloud(frozen).ToString());
            Func<RunData, double, double, int> path = (run, from, to) => { var p = new PathChart(); p.Show(run, Analyzer.Analyze(run), from, to); return Inked(p, 400, 200, Pixel.Lit); };
            Check("path: the late report is marked", path(oneLost, 2.5, 3.5) == 36, path(oneLost, 2.5, 3.5).ToString());
            Check("path: a second without it has no mark", path(oneLost, 5, 6) == 0, path(oneLost, 5, 6).ToString());
            Check("path: a stretch without reports is empty, not an error", path(frozen, 6.01, 6.1) == 0, "");
            foreach (double w in new[] { 0.0, 1, 151 })
                Check("graphs survive a window " + w + " wide", Try(() =>
                {
                    var c = new WaitCloud(); c.Show(oneLost, Analyzer.Analyze(oneLost));
                    var p = new PathChart(); p.Show(oneLost, Analyzer.Analyze(oneLost), 2.5, 3.5);
                    foreach (FrameworkElement e in new FrameworkElement[] { c, p }) { e.Measure(new Size(w, 80)); e.Arrange(new Rect(0, 0, w, 80)); e.UpdateLayout(); }
                    return "fine";
                }) == "fine", "error");

            InFolder((dir, store) =>
            {
                int minute = 0;
                foreach (int every in new[] { 100, 1000, 20 })      // the middle one, the best and then the worst
                {
                    RunData run = make(new Fake { Drop = (i, us) => i % every == 0 });
                    run.Device = "Three";
                    run.When = new DateTime(2026, 1, 2, 15, minute++, 0);
                    store.Save(run, Analyzer.Analyze(run));
                }
                Recording one = new ReviewLoader(store).Load()[0].Recording;
                Check("the graphs open the middle test, not the newest", one.Run.When.Minute == 0, one.Run.When.Minute.ToString());
            });

            InFolder((dir, store) =>
            {
                Func<string, RunData, int, string> save = (device, run, minute) =>
                {
                    run.Device = device;
                    run.When = new DateTime(2026, 1, 2, 15, minute, 0);
                    return store.Save(run, Analyzer.Analyze(run));
                };
                save("Steady", perfect, 1);
                string gone = save("Freezer", frozen, 2);
                var check = new CheckRecord { Kind = "wheel", Device = "Clicks only", When = new DateTime(2026, 1, 1) };
                check.Lines.Add(new CheckLine { Part = "Wheel", Count = 40 });
                store.SaveCheck(check);
                var loader = new ReviewLoader(store);
                List<MouseReview> mice = loader.Load();
                var s = new MainScreen(store);
                s.ShowReviews(mice);
                Func<string, string> text = n => { object e = s.Window.FindName(n); return e is PixelText ? ((PixelText)e).Text : ((TextBlock)e).Text; };
                Func<string, bool> shown = n => ((FrameworkElement)s.Window.FindName(n)).Visibility == Visibility.Visible;
                Func<string, List<string>> lines = n => ((Panel)s.Window.FindName(n)).Children.Cast<TextBlock>().Select(t => t.Text).ToList();
                MouseReview freezer = mice.Find(m => m.Name == "Freezer"), steady = mice.Find(m => m.Name == "Steady"), clicks = mice.Find(m => m.Name == "Clicks only");
                Check("the newest mouse is open, with all three to choose from", text("ReviewName") == "Freezer" && ((Panel)s.Window.FindName("Mice")).Children.Count == 4, text("ReviewName"));
                Check("a freeze that is drawn lower says so", text("ReviewWaitsNote").Contains("Waits over 8 ms are drawn at 8 ms."), text("ReviewWaitsNote"));
                Check("the path shows the second around the freeze", text("ReviewPathNote").Contains("5.6 s to 6.6 s"), text("ReviewPathNote"));
                Check("the page lists the same points as the text", lines("ReviewWeak").Count == 4 && lines("ReviewWeak").All(l => Reviewer.AsText(freezer).Contains("- " + l)), string.Join(" ", lines("ReviewWeak").ToArray()));
                Check("the score at the top and at the end are the same", text("ReviewScore") == text("FinalScore") && text("FinalScore") == Analyzer.Ten(freezer.Score), text("FinalScore"));

                s.ShowReview(steady);
                Check("a steady mouse has nothing weak, and nothing is drawn lower", lines("ReviewWeak").Single() == "Nothing found." && !text("ReviewWaitsNote").Contains("Waits over"), lines("ReviewWeak")[0]);
                s.ShowReview(clicks);
                Check("a mouse without a polling test hides the polling graphs", !shown("ReviewPolling") && shown("ReviewChecks") && lines("ReviewToDo").Contains("Run 3 polling tests at the same rate."), "");
                s.ShowReview(freezer);
                Check("and they come back for the next mouse", shown("ReviewPolling") && shown("ReviewGraphs"), "");

                var root = (FrameworkElement)s.Window.Content;
                s.ShowPage("PageReview");
                var graphs = new List<byte[]>();
                foreach (int width in new[] { 900, 1800 })
                {
                    Lay(root, width);
                    var card = (FrameworkElement)s.Window.FindName("ReviewCard");
                    double before = card.ActualWidth;
                    List<BitmapSource> two = s.ReviewPictures().ConvertAll(p => (BitmapSource)p.Frames[0]);
                    Check("in a window " + width + " wide the review is two pictures of 7:8", two.Count == 2 && two.All(p => Math.Abs(8.0 * p.PixelWidth / p.PixelHeight - 7) < 0.01),
                        string.Join(", ", two.Select(p => p.PixelWidth + " x " + p.PixelHeight).ToArray()));
                    var px = new byte[two[1].PixelWidth * two[1].PixelHeight * 4];
                    two[1].CopyPixels(px, two[1].PixelWidth * 4, 0);
                    graphs.Add(px);
                    Check("and the page keeps its width", before > 0 && card.ActualWidth == before, before + " to " + card.ActualWidth);
                }
                Check("a narrow window cuts nothing off the pictures", graphs[0].SequenceEqual(graphs[1]), "different");
                s.ShowReview(clicks);
                Lay(root, 900);
                Check("a mouse without a polling test needs one picture", s.ReviewPictures().Count == 1, s.ReviewPictures().Count.ToString());
                s.ShowReview(freezer);
                Check("one picture keeps the chosen name, two are numbered", MainScreen.PicturePaths(Path.Combine(dir, "a.b review.png"), 1).Single() == Path.Combine(dir, "a.b review.png")
                    && MainScreen.PicturePaths(Path.Combine(dir, "a.b review.png"), 2).SequenceEqual(new[] { Path.Combine(dir, "a.b review 1.png"), Path.Combine(dir, "a.b review 2.png") }), "");

                freezer.Recording = null;
                s.ShowReview(freezer);
                Check("without its recording only the graphs of the test are hidden", shown("ReviewPolling") && !shown("ReviewGraphs"), "");
                File.Delete(gone);
                s.ShowReviews(loader.Load());
                Check("a deleted test leaves the review", text("ReviewName") == "Steady", text("ReviewName"));

                RunData big = make(new Fake { Hz = 8000, Seconds = 60, JitterUs = 12, Counts = 3 });
                save("Fast", big, 3);
                Stopwatch clock = Stopwatch.StartNew();
                mice = loader.Load();
                s.ShowReviews(mice);
                Check("the mouse you were looking at stays open", text("ReviewName") == "Steady", text("ReviewName"));
                s.ShowReview(mice.Find(m => m.Name == "Fast"));
                Check("a minute at 8,000 Hz is reviewed", text("ReviewName") == "Fast" && text("ReviewSpreadNote").StartsWith("At 8,000 Hz."), text("ReviewName"));
                Check("within 20 seconds", clock.Elapsed.TotalSeconds < 20, clock.Elapsed.TotalSeconds.ToString("0.0"));
            });
        }
    }
}

using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MouseMan
{
    /// <summary>Draws each page to a PNG without showing a window, to check the layout.</summary>
    static class Render
    {
        public static int Pages(string dir)
        {
            Directory.CreateDirectory(dir);
            string history = Path.Combine(dir, "history");
            if (Directory.Exists(history)) Directory.Delete(history, true);
            var store = new Store(history);

            var rnd = new Random(3);
            RunData good = new Tests.Fake { Hz = 1000, JitterUs = 60 }.Make();
            good.Device = "Example mouse"; good.When = new DateTime(2026, 1, 2, 15, 4, 0);
            RunData bad = new Tests.Fake
            {
                Hz = 4000, JitterUs = 30, Expected = 4000,
                Drop = (i, us) => (us > 6.1e6 && us < 6.16e6) || rnd.NextDouble() < (us > 3e6 && us < 5e6 ? 0.15 : 0.01),
                Speed = us => us > 8e6 && us < 8.8e6 ? 0 : 1
            }.Make();
            bad.Device = "Example wireless mouse"; bad.Label = "front port"; bad.When = new DateTime(2026, 1, 2, 15, 9, 0);
            store.Save(good, Analyzer.Analyze(good));
            store.Save(bad, Analyzer.Analyze(bad));

            var m = new MainScreen(store);
            Shot(m, dir, "1-start");
            m.ShowResult(good, Analyzer.Analyze(good));
            Shot(m, dir, "2-good");
            m.ShowResult(bad, Analyzer.Analyze(bad));
            Shot(m, dir, "3-bad");
            m.SaveCharts(Path.Combine(dir, "3-bad-charts.png"));

            var b = new ButtonStats[5];
            for (int i = 0; i < 5; i++) b[i] = new ButtonStats();
            for (int i = 0; i < 12; i++) { b[0].Press(i * 200); b[0].Release(i * 200 + 80); }
            b[0].Press(2288); b[0].Release(2350);
            b[1].Press(0);
            var w = new WheelStats();
            for (int i = 0; i < 24; i++) w.Step(-120, i * 40);
            for (int i = 0; i < 22; i++) w.Step(120, 5000 + i * 40);
            for (int i = 0; i < 2; i++) { b[3].Press(i * 300); b[3].Release(i * 300 + 70); }
            var keys = new MouseKeys();
            keys.Key(0x12, false, true); keys.Key(0x27, false, true);
            m.ShowCounts(b, keys, w);
            ((System.Windows.Controls.RadioButton)m.Window.FindName("Step2")).IsChecked = true;
            Shot(m, dir, "4-buttons");
            ((System.Windows.Controls.RadioButton)m.Window.FindName("Step3")).IsChecked = true;
            Shot(m, dir, "5-wheel");
            m.RefreshHistory();
            m.ShowPage("PageHistory");
            Shot(m, dir, "6-history");
            Actuation(dir);
            Circles(Path.Combine(dir, "9-circles.png"), 1280, 800);
            return Review(dir, ExampleMice(), "7-review");
        }

        /// <summary>The page for magnetic buttons: without a mouse, and in the middle of a few clicks.</summary>
        static void Actuation(string dir)
        {
            var m = new MainScreen(new Store(Path.Combine(dir, "none")));
            m.ShowPage("PageActuation");
            ((System.Windows.Controls.RadioButton)m.Window.FindName("TabCheckup")).IsChecked = false;
            m.ShowTravelStatus(TravelStatus.NoMouse, null);
            m.MoveTravelCharts(0);
            Shot(m, dir, "9-actuation-none");

            // Any mouse at all: quick clicks with the left button, and the right one held.
            for (int ms = 500; ms < 3300; ms += ms < 1500 ? 400 : 140)
            {
                m.OnTravelButtons("1234:5678", 1, ms, "Example mouse");
                m.OnTravelButtons("1234:5678", 2, ms + 62 + ms % 37, "Example mouse");
            }
            m.OnTravelButtons("1234:5678", 4, 900, "Example mouse");
            m.OnTravelButtons("1234:5678", 8, 1500, "Example mouse");
            m.OnTravelButtons("1234:5678", 4, 2600, "Example mouse");
            m.MoveTravelCharts(3400);
            Shot(m, dir, "9-actuation-onoff");
            var mouse = new MouseLink { Name = "Example magnetic mouse", Id = "3434:D086" };
            m.ShowTravelStatus(TravelStatus.Live, mouse);
            const int end = 3400;
            var down = new bool[2];
            for (int ms = 0; ms <= end; ms += 50)
            {
                // The left button is clicked in a rhythm, the right one is slowly pushed once.
                int left = Math.Max(0, (int)(75 * Math.Sin(ms / 130.0) - 14)), right = Math.Max(0, (int)(60 * Math.Sin((ms - 900) / 800.0)));
                int[] travel = { Math.Min(65, left), right }, at = { 25, 45 };
                for (int i = 0; i < 2; i++)
                    if (travel[i] >= at[i] != down[i])
                    {
                        down[i] = !down[i];
                        m.OnTravelButtons("3434:D086", (ushort)((down[i] ? 1 : 2) << (2 * i)), ms);
                    }
                m.ShowTravel(ms, KeychronDriver.Read(Tests.TravelAnswer(travel[0], travel[1])));
            }
            m.MoveTravelCharts(end);
            Shot(m, dir, "9-actuation");
            m.ShowTravel(end, KeychronDriver.Read(Tests.TravelAnswer(0, 0, false)));
            m.MoveTravelCharts(end);
            Shot(m, dir, "9-actuation-optical");

            // Found by listening: a percentage, and the right button still to do.
            m.ShowTravelStatus(TravelStatus.NoMouse, null);
            mouse = new MouseLink { Name = "Example unknown mouse", Id = "1234:5678" };
            for (int ms = 0; ms <= end; ms += 50)
                m.ShowHeard(ms, mouse, new System.Collections.Generic.List<ButtonTravel> { new ButtonTravel { Scale = TravelScale.Percent,
                    Travel = Math.Max(0, (int)(100 * Math.Sin(ms / 400.0))), Actuation = 43, TravelNote = "of your deepest press", ActuationNote = "measured, from your presses" } });
            m.MoveTravelCharts(end);
            Shot(m, dir, "9-actuation-heard");
        }

        /// <summary>The circle game a few seconds into a test, with a made-up hand playing it.</summary>
        static void Circles(string path, int width, int height)
        {
            var screen = new CircleScreen(new CircleGame(11), 10) { UseLayoutRounding = true };
            System.Windows.Documents.TextElement.SetForeground(screen, Pixel.Paint('w'));
            System.Windows.Documents.TextElement.SetFontFamily(screen, new FontFamily("Segoe UI"));
            screen.Measure(new Size(width, height));
            screen.Arrange(new Rect(0, 0, width, height));
            screen.UpdateLayout();
            double at = -Capture.LeadInSec;
            Tests.Hand(screen.Game, 1.6, 800, 7.1, null, null, 60, (dx, dy) => screen.Step(dx, dy, 1 / 60.0, at += 1 / 60.0));
            screen.Measure(new Size(width, height));
            screen.Arrange(new Rect(0, 0, width, height));
            screen.UpdateLayout();
            var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(screen);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(path)) png.Save(f);
        }

        /// <summary>Two made-up mice with a good number of tests, for the pictures of the review.</summary>
        static System.Collections.Generic.List<MouseReview> ExampleMice()
        {
            var tests = new System.Collections.Generic.List<TestRecord>();
            var runs = new System.Collections.Generic.Dictionary<TestRecord, Recording>();
            var day = new DateTime(2026, 1, 2, 15, 0, 0);
            Action<string, int, double, double> add = (name, hz, jitter, loss) =>
            {
                var rnd = new Random(tests.Count);
                RunData run = new Tests.Fake { Hz = hz, JitterUs = jitter * 1e6 / hz, Drop = (i, us) => rnd.NextDouble() < loss * (us % 3e6 > 2e6 ? 3 : 0.2),
                    Speed = us => 1 + 0.6 * Math.Sin(us / 3e5) }.Make();
                run.When = day.AddMinutes(tests.Count);
                Circling(run);
                var one = new Recording { Run = run, Result = Analyzer.Analyze(run) };
                var test = new TestRecord { When = run.When, Device = name, ExpectedHz = hz, Result = one.Result };
                runs[test] = one;
                tests.Add(test);
            };
            foreach (double loss in new[] { 0.02, 0.05 }) add("Example office mouse", 125, 0.3, loss);
            foreach (double loss in new[] { 0.0002, 0.0005, 0.0003, 0.002, 0.0001 }) add("Example wireless mouse", 1000, 0.12, loss);
            foreach (double loss in new[] { 0.004, 0.012, 0.006 }) add("Example wireless mouse", 4000, 0.3, loss);
            var checks = new System.Collections.Generic.List<CheckRecord>();
            var b = new CheckRecord { Kind = "buttons", Device = "Example wireless mouse", When = day };
            b.Lines.Add(new CheckLine { Part = "Left", Count = 120, Faults = 1, HoldMs = 78 });
            b.Lines.Add(new CheckLine { Part = "Right", Count = 60, HoldMs = 84 });
            b.Lines.Add(new CheckLine { Part = "Middle", Count = 40, HoldMs = 102 });
            checks.Add(b);
            var w = new CheckRecord { Kind = "wheel", Device = "Example wireless mouse", When = day };
            w.Lines.Add(new CheckLine { Part = "Wheel", Count = 240 });
            checks.Add(w);
            var mice = Reviewer.Build(tests, checks);
            foreach (MouseReview m in mice) m.Recording = runs[m.Best.Typical];
            return mice;
        }

        /// <summary>Bends the straight line of a made-up run into the uneven circles of a hand.</summary>
        static void Circling(RunData run)
        {
            for (int i = 0; i < run.T.Length; i++)
            {
                double s = run.T[i] / 1e6, turn = 2 * Math.PI * 1.7 * s, far = run.Dx[i];
                run.Dx[i] = (int)Math.Round(far * Math.Cos(turn) + 0.8 * Math.Sin(2.3 * s));
                run.Dy[i] = (int)Math.Round(far * Math.Sin(turn) * 0.9 + 0.6 * Math.Cos(1.7 * s));
            }
        }

        /// <summary>Draws the review of all tests in a folder, and prints it as text.</summary>
        public static int ReviewOf(string dir, string folder)
        {
            Directory.CreateDirectory(dir);
            var mice = new ReviewLoader(new Store(folder)).Load();
            foreach (MouseReview r in mice) Console.WriteLine(Reviewer.AsText(r) + "\n" + string.Join("\n", r.ToDo.ToArray()));
            return Review(dir, mice, "7-review");
        }

        static int Review(string dir, System.Collections.Generic.List<MouseReview> mice, string name)
        {
            var m = new MainScreen(new Store(Path.Combine(dir, "none")));
            m.ShowReviews(mice);
            m.ShowPage("PageReview");
            ((System.Windows.Controls.RadioButton)m.Window.FindName("TabCheckup")).IsChecked = false;
            Shot(m, dir, name);
            var pictures = m.ReviewPictures();
            for (int i = 0; i < pictures.Count; i++)
                using (var f = File.Create(Path.Combine(dir, "8-review-picture-" + (i + 1) + ".png"))) pictures[i].Save(f);
            return 0;
        }

        /// <summary>Draws the result of a saved run, at two zooms.</summary>
        public static int Run(string dir, string csv)
        {
            Directory.CreateDirectory(dir);
            var m = new MainScreen(new Store(Path.Combine(dir, "none")));
            RunData run = Store.Load(csv);
            m.ShowResult(run, Analyzer.Analyze(run));
            Shot(m, dir, "2-run");
            // As if pointing at the middle of the closer look, where the longest wait is.
            var look = (ReportChart)((System.Windows.Controls.Border)m.Window.FindName("LookChart")).Child;
            look.Hover(new Point(62 + (look.ActualWidth - 70) * 0.575, 80));
            Shot(m, dir, "2-run-pointing", 924);
            var zoom = (System.Windows.Controls.Panel)m.Window.FindName("Zoom");
            ((System.Windows.Controls.RadioButton)zoom.Children[3]).IsChecked = true;
            Shot(m, dir, "3-run-far");
            return 0;
        }

        /// <summary>Writes the program icon from the pixel pictures.</summary>
        public static int Icon(string path)
        {
            // Each size is a whole multiple of a drawing made for it, so its pixels stay square.
            int[] sizes = { 16, 24, 32, 48, 64, 256 }, drawn = { 16, 24, 32, 24, 32, 32 };
            var images = new byte[sizes.Length][];
            for (int i = 0; i < sizes.Length; i++)
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(MainScreen.Picture("icon-" + drawn[i], sizes[i] / drawn[i])));
                using (var m = new MemoryStream()) { png.Save(m); images[i] = m.ToArray(); }
            }
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int at = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)sizes[i]); w.Write((byte)sizes[i]); w.Write((short)0);    // 256 is stored as 0
                    w.Write((short)1); w.Write((short)32); w.Write(images[i].Length); w.Write(at);
                    at += images[i].Length;
                }
                foreach (byte[] image in images) w.Write(image);
            }
            return 0;
        }

        static void Shot(MainScreen m, string dir, string name, int W = 1064)
        {
            int H = name[0] == '2' || name[0] == '3' ? 3300 : name[0] == '7' ? 2700 : 840;
            var root = (FrameworkElement)m.Window.Content;
            m.Window.Content = null;
            var host = new System.Windows.Controls.Border { Background = m.Window.Background, Child = root };
            System.Windows.Documents.TextElement.SetForeground(host, m.Window.Foreground);
            System.Windows.Documents.TextElement.SetFontFamily(host, m.Window.FontFamily);
            System.Windows.Documents.TextElement.SetFontSize(host, m.Window.FontSize);
            host.Resources = m.Window.Resources;
            // ListView rows are created by the dispatcher, so let it run between two layout passes.
            for (int i = 0; i < 2; i++)
            {
                host.Measure(new Size(W, H));
                host.Arrange(new Rect(0, 0, W, H));
                host.UpdateLayout();
                host.Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
            var bmp = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(host);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(Path.Combine(dir, name + ".png"))) png.Save(f);
            host.Child = null;
            m.Window.Content = root;
        }
    }
}

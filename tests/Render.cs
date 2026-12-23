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

        /// <summary>Writes the program icon from the pixel picture.</summary>
        public static int Icon(string path)
        {
            int[] sizes = { 16, 32, 48, 256 };
            var images = new byte[sizes.Length][];
            for (int i = 0; i < sizes.Length; i++)
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(MainScreen.Picture("icon", sizes[i] / 16)));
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
            int H = name[0] == '2' || name[0] == '3' ? 2700 : 840;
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

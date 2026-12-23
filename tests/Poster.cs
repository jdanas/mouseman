using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MouseMan
{
    /// <summary>
    /// Draws docs/poster.png: one second of a 1,000 Hz mouse as 1,000 squares, 13 of them empty.
    /// </summary>
    static class Poster
    {
        const int W = 1200, H = 1500, Edge = 80;
        const int Columns = 40, Rows = 25, Pitch = 26, Square = 16;

        // Five single misses, a pair, and one longer dropout, the way a real fault tends to look.
        static readonly HashSet<int> Missing = new HashSet<int> {
            93, 268, 405, 731, 912, 556, 557, 822, 823, 824, 825, 826, 827 };

        public static int Draw(string path)
        {
            if (Missing.Count != 13 || Columns * Rows != 1000) throw new InvalidOperationException("The poster's numbers must be true.");
            var page = new Canvas { Width = W, Height = H, Background = Pixel.Page, UseLayoutRounding = true };

            Put(page, new Sprite { Picture = "logo", Size = 4 }, Edge, 72);
            Put(page, new PixelText { Text = "MouseMan", Size = 5 }, Edge + 52, 80);
            FrameworkElement free = Words("Free for Windows", 28, Pixel.Mid);
            free.Measure(new Size(W, H));
            Put(page, free, W - Edge - free.DesiredSize.Width, 76);

            Put(page, new Reports(), Edge, 172);
            Put(page, Words("Example: one second from a 1,000 Hz mouse. Find the 13 reports that never came.", 25, Pixel.Mid), Edge, 840);

            Put(page, new PixelText { Text = "Your mouse", Size = 18 }, Edge, 926);
            Put(page, new PixelText { Text = "skipped 13.", Size = 18 }, Edge, 1116);

            Put(page, Words("MouseMan checks your polling rate, buttons and wheel.", 30, Pixel.Ink), Edge, 1330);
            Put(page, new PixelText { Text = "github.com/jdanas/mouseman", Size = 4 }, Edge, 1392);

            page.Measure(new Size(W, H));
            page.Arrange(new Rect(0, 0, W, H));
            page.UpdateLayout();
            var bmp = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(page);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(path)) png.Save(f);
            return 0;
        }

        static TextBlock Words(string text, double size, Brush ink)
        {
            return new TextBlock { Text = text, FontFamily = new FontFamily("Segoe UI"), FontSize = size, Foreground = ink };
        }

        static void Put(Canvas on, FrameworkElement what, double x, double y)
        {
            Canvas.SetLeft(what, x);
            Canvas.SetTop(what, y);
            on.Children.Add(what);
        }

        class Reports : FrameworkElement
        {
            public Reports() { RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); }

            protected override void OnRender(DrawingContext dc)
            {
                for (int i = 0; i < Columns * Rows; i++)
                {
                    // Spread so the first and last square touch the margins the text uses.
                    double x = Math.Round(i % Columns * (W - 2.0 * Edge - Square) / (Columns - 1)), y = i / Columns * Pitch;
                    dc.DrawRectangle(Missing.Contains(i) ? Pixel.Rule : Pixel.Ink, null, new Rect(x, y, Square, Square));
                    if (Missing.Contains(i)) dc.DrawRectangle(Pixel.Page, null, new Rect(x + 2, y + 2, Square - 4, Square - 4));
                }
            }
        }
    }
}

using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MouseMan
{
    /// <summary>
    /// Draws docs/poster.png: the mouse in vault colours, in front of a vault door. The picture is tests/poster-art.png, in which one pixel
    /// stands for a block of five by five. The words are set here.
    /// </summary>
    static class Poster
    {
        const int W = 1200, H = 1500, Edge = 60, Block = 5;

        public static int Draw(string path)
        {
            Pixel.Dark = false;         // the poster is in the light theme
            var art = new BitmapImage();
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("poster-art.png"))
            {
                art.BeginInit();
                art.CacheOption = BitmapCacheOption.OnLoad;
                art.StreamSource = s;
                art.EndInit();
            }
            if (art.PixelWidth * Block != W || art.PixelHeight * Block != H) throw new InvalidOperationException("The art does not fit the poster.");

            var page = new Canvas { Width = W, Height = H, UseLayoutRounding = true };
            var picture = new Image { Source = art, Width = W, Height = H, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);
            Put(page, picture, 0, 0);

            Brush cream = Pixel.Paint('w');
            Put(page, new PixelText { Text = "Will your mouse survive?", Size = 8, Foreground = cream }, Edge, 1346);
            Put(page, new TextBlock { Text = "Free mouse checkup for Windows", FontFamily = new FontFamily("Segoe UI"), FontSize = 27, Foreground = cream }, Edge, 1430);
            var address = new PixelText { Text = "github.com/jdanas/mouseman", Size = 3, Foreground = cream };
            address.Measure(new Size(W, H));
            Put(page, address, W - Edge - address.DesiredSize.Width, 1440);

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

        static void Put(Canvas on, FrameworkElement what, double x, double y)
        {
            Canvas.SetLeft(what, x);
            Canvas.SetTop(what, y);
            on.Children.Add(what);
        }
    }
}

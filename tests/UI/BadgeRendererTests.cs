using System.IO;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NUnit.Framework;
using RecompNite.UI;

namespace RecompNite.Tests.UI
{
    [TestFixture, Apartment(ApartmentState.STA)]
    public class BadgeRendererTests
    {
        [Test]
        public void Render_WideImage_IsCroppedToTheCentre_WithTheBlockBottomRight()
        {
            // 300x100: blue left third, green middle, blue right third; the square crop keeps only green
            var pixels = new byte[300 * 100 * 4];
            for (var y = 0; y < 100; y++)
                for (var x = 0; x < 300; x++)
                {
                    var i = (y * 300 + x) * 4;
                    var green = x >= 100 && x < 200;
                    pixels[i] = (byte)(green ? 0 : 255);
                    pixels[i + 1] = (byte)(green ? 255 : 0);
                    pixels[i + 3] = 255;
                }
            var source = BitmapSource.Create(300, 100, 96, 96, PixelFormats.Bgra32, null, pixels, 300 * 4);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            byte[] png;
            using (var ms = new MemoryStream()) { encoder.Save(ms); png = ms.ToArray(); }

            var output = Decode(BadgeRenderer.Render(png));

            Assert.That(output.PixelWidth, Is.EqualTo(128));
            Assert.That(output.PixelHeight, Is.EqualTo(128));
            Assert.That(Pixel(output, 4, 4), Is.EqualTo(Color.FromRgb(0, 255, 0)));
            // inside the block, clear of the R and the rounded corner
            Assert.That(Pixel(output, 85, 110), Is.EqualTo(Color.FromRgb(0xE5, 0x53, 0x3D)));
        }

        [Test]
        public void Render_NoSource_DrawsThePlainTile()
        {
            var output = Decode(BadgeRenderer.Render(null));

            Assert.That(output.PixelWidth, Is.EqualTo(128));
            Assert.That(Pixel(output, 4, 4), Is.EqualTo(Color.FromRgb(0x2B, 0x2D, 0x31)));
        }

        [Test]
        public void Render_UnreadableBytes_ReturnsNull()
        {
            Assert.That(BadgeRenderer.Render(new byte[] { 1, 2, 3, 4 }), Is.Null);
        }

        private static BitmapSource Decode(byte[] png)
        {
            using (var ms = new MemoryStream(png))
                return new FormatConvertedBitmap(BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0], PixelFormats.Bgra32, null, 0);
        }

        private static Color Pixel(BitmapSource image, int x, int y)
        {
            var p = new byte[4];
            image.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), p, 4, 0);
            return Color.FromRgb(p[2], p[1], p[0]);
        }
    }
}

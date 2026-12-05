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
            Assert.That(Pixel(output, 85, 110), Is.EqualTo(Color.FromRgb(0x1E, 0x3A, 0x8A)));
        }

        [Test]
        public void IsStyle1Badge_KnowsTheRedBlock_NotTheCurrentOne()
        {
            var red = BitmapSource.Create(128, 128, 96, 96, PixelFormats.Bgra32, null, Fill(128 * 128, 0x3D, 0x53, 0xE5), 128 * 4);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(red));
            byte[] png;
            using (var ms = new MemoryStream()) { encoder.Save(ms); png = ms.ToArray(); }

            Assert.That(BadgeRenderer.IsStyle1Badge(png), Is.True);
            Assert.That(BadgeRenderer.IsStyle1Badge(BadgeRenderer.Render(null)), Is.False);
        }

        private static byte[] Fill(int count, byte b, byte g, byte r)
        {
            var pixels = new byte[count * 4];
            for (var i = 0; i < pixels.Length; i += 4) { pixels[i] = b; pixels[i + 1] = g; pixels[i + 2] = r; pixels[i + 3] = 255; }
            return pixels;
        }

        [Test]
        public void Render_NoSource_DrawsThePlainTile()
        {
            var output = Decode(BadgeRenderer.Render(null));

            Assert.That(output.PixelWidth, Is.EqualTo(128));
            Assert.That(Pixel(output, 4, 4), Is.EqualTo(Color.FromRgb(0x2B, 0x2D, 0x31)));
        }

        // the Recomps view decodes covers at tile size through the same header-checked read
        [Test]
        public void SafeImageRead_ScalesDownToCoverTheSize_NeverUp()
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(300, 100, 96, 96, PixelFormats.Bgra32, null, new byte[300 * 100 * 4], 300 * 4)));
            byte[] png;
            using (var ms = new MemoryStream()) { encoder.Save(ms); png = ms.ToArray(); }

            var small = SafeImage.Read(png, 30, 30);
            var large = SafeImage.Read(png, 600, 600);

            Assert.That((small.PixelWidth, small.PixelHeight), Is.EqualTo((90, 30)));
            Assert.That(small.IsFrozen, Is.True);
            Assert.That((large.PixelWidth, large.PixelHeight), Is.EqualTo((300, 100)));
        }

        [Test]
        public void Render_UnreadableBytes_ReturnsNull()
        {
            Assert.That(BadgeRenderer.Render(new byte[] { 1, 2, 3, 4 }), Is.Null);
        }

        [Test]
        public void Render_HeaderDeclaringHugeDimensions_IsRejectedBeforeDecoding()
        {
            // a real 1x1 PNG whose header is rewritten to claim 60000x60000 (14 GB once decoded)
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4)));
            byte[] png;
            using (var ms = new MemoryStream()) { encoder.Save(ms); png = ms.ToArray(); }
            WriteBigEndian(png, 16, 60000);
            WriteBigEndian(png, 20, 60000);
            WriteBigEndian(png, 29, Crc32(png, 12, 17));

            Assert.That(BadgeRenderer.Render(png), Is.Null);
        }

        private static void WriteBigEndian(byte[] b, int at, uint value)
        {
            b[at] = (byte)(value >> 24);
            b[at + 1] = (byte)(value >> 16);
            b[at + 2] = (byte)(value >> 8);
            b[at + 3] = (byte)value;
        }

        // the PNG chunk checksum, so the decoder reads the forged header instead of rejecting it as corrupt
        private static uint Crc32(byte[] b, int start, int length)
        {
            var crc = 0xFFFFFFFFu;
            for (var i = start; i < start + length; i++)
            {
                crc ^= b[i];
                for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
            return ~crc;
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

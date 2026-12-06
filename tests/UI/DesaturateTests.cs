using System.Windows.Media;
using System.Windows.Media.Imaging;
using NUnit.Framework;
using RecompNite.UI;

namespace RecompNite.Tests.UI
{
    [TestFixture]
    public class DesaturateTests
    {
        [Test]
        public void Muted_MovesColourPartWayToGrey_KeepsGreyAndAlpha_OnceAPicture()
        {
            // BGRA: a mid grey, then a pure red at half alpha
            var source = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 128, 128, 128, 255, 0, 0, 255, 128 }, 8);
            source.Freeze();

            var muted = (BitmapSource)Desaturate.Muted(source);
            var pixels = new byte[8];
            muted.CopyPixels(pixels, 8, 0);

            // red's luma is 0.299 * 255 = 76.2; 45% of the way: blue/green 0 -> 34, red 255 -> 175
            Assert.That(pixels, Is.EqualTo(new byte[] { 128, 128, 128, 255, 34, 34, 175, 128 }));
            Assert.That(Desaturate.Muted(source), Is.SameAs(muted));
        }
    }
}

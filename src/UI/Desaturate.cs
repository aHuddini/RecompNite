using System;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RecompNite.UI
{
    // Part-grey copies of pictures, made once on the CPU. An Effect would do it on the GPU, but WPF runs an effect again
    // on every frame the picture moves, and a page of muted covers made the Recomps view scroll slowly.
    public static class Desaturate
    {
        // Tuning: how far an uninstalled game's cover goes toward grey; enough to tell at a glance, not so far the art is lost
        internal const double MutedAmount = 0.45;

        // one copy per picture; the strips are shared by every cover, so theirs is made once
        private static readonly ConditionalWeakTable<ImageSource, BitmapSource> Copies = new ConditionalWeakTable<ImageSource, BitmapSource>();

        // the picture drawn part grey, for a game not installed; a picture that cannot be read is returned as it is
        public static ImageSource Muted(ImageSource image)
        {
            if (!(image is BitmapSource bitmap)) return image;
            return Copies.GetValue(image, _ => Make(bitmap, MutedAmount));
        }

        private static BitmapSource Make(BitmapSource bitmap, double amount)
        {
            try
            {
                var bgra = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
                var stride = bgra.PixelWidth * 4;
                var pixels = new byte[stride * bgra.PixelHeight];
                bgra.CopyPixels(pixels, stride, 0);
                Pixels(pixels, amount);
                var copy = BitmapSource.Create(bgra.PixelWidth, bgra.PixelHeight, bitmap.DpiX, bitmap.DpiY, PixelFormats.Bgra32, null, pixels, stride);
                copy.Freeze();
                return copy;
            }
            catch (Exception) { return bitmap; }
        }

        // BGRA bytes moved toward their luma (Rec. 601 weights) in place; alpha is left alone
        internal static void Pixels(byte[] bgra, double amount)
        {
            for (var i = 0; i + 3 < bgra.Length; i += 4)
            {
                double b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
                var grey = 0.299 * r + 0.587 * g + 0.114 * b;
                bgra[i] = (byte)Math.Round(b + (grey - b) * amount);
                bgra[i + 1] = (byte)Math.Round(g + (grey - g) * amount);
                bgra[i + 2] = (byte)Math.Round(r + (grey - r) * amount);
            }
        }
    }
}

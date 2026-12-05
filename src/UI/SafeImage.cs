using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RecompNite.UI
{
    // Decodes remote image bytes. The headers are read first, and an image with too many frames or too large a side is
    // refused before any pixel is decoded: a hostile image can declare huge dimensions or thousands of frames to exhaust
    // memory. Safe on any thread; the result is frozen.
    public static class SafeImage
    {
        // Tuning
        // catalog icons are 512 px and covers about 1000 px; 4096 bounds a full decode at 64 MB
        private const int MaxSourceSide = 4096;
        // an icon file holds a handful of sizes
        private const int MaxFrames = 16;

        // the largest frame, scaled down (never up) to just cover width x height; null when unreadable, over the limits, or
        // narrower than minWidth (a README's icons and badges, when screenshots are wanted)
        public static BitmapSource Read(byte[] bytes, int width, int height, int minWidth = 0)
        {
            if (bytes == null) return null;
            try
            {
                using (var stream = new MemoryStream(bytes))
                {
                    // DelayCreation with no cache reads only the headers here; pixels are decoded below, at the scaled size
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                    if (decoder.Frames.Count == 0 || decoder.Frames.Count > MaxFrames) return null;
                    var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
                    if (frame.PixelWidth <= 0 || frame.PixelHeight <= 0 || frame.PixelWidth > MaxSourceSide || frame.PixelHeight > MaxSourceSide) return null;
                    if (frame.PixelWidth < minWidth) return null;

                    var scale = Math.Max((double)width / frame.PixelWidth, (double)height / frame.PixelHeight);
                    var source = scale < 1 ? new TransformedBitmap(frame, new ScaleTransform(scale, scale)) : (BitmapSource)frame;
                    // decoded now, while the stream is open, so the frozen result holds only the scaled pixels
                    var decoded = new CachedBitmap(source, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    decoded.Freeze();
                    return decoded;
                }
            }
            catch (Exception)
            {
                // remote bytes: the decoders throw a range of types for formats they do not know or files they cannot read
                return null;
            }
        }
    }
}

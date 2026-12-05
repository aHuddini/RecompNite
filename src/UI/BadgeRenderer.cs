using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RecompNite.UI
{
    // Draws a RecompNite game's icon: the source image centre-cropped to a square, with a small "R" block in the
    // bottom-right corner. WPF drawing: call it on an STA thread.
    public static class BadgeRenderer
    {
        // the drawing's version: bump it when the look changes, and games still wearing an older badge RecompNite drew are
        // badged again. 1: red block; 2: dark blue block with a light outline.
        public const int Style = 2;

        // Tuning
        // Playnite shows icons from 16 to 64 px; 128 stays sharp at all of them
        private const int Size = 128;
        // about 38% of the width keeps the R readable at the 16-20 px list size
        private const double BlockFraction = 0.38;
        private const double CornerFraction = 0.2;
        private const double Inset = 3;
        // a thin light ring so the dark block stands out on dark icons; navy alone already contrasts with light ones
        private const double OutlineWidth = 1.5;
        private const byte OutlineAlpha = 0x6B; // about 42% white
        private const double LetterFraction = 0.62;
        // Header limits, checked before any pixel is decoded: a hostile image can declare huge dimensions or thousands of
        // frames to exhaust memory. Catalog icons are 512 px and covers about 1000 px; 4096 bounds a full decode at 64 MB.
        private const int MaxSourceSide = 4096;
        // an icon file holds a handful of sizes
        private const int MaxFrames = 16;

        // dark blue reads as a label; the first style's red looked like a warning on every game
        private static readonly Brush BlockFill = Frozen(Color.FromRgb(0x1E, 0x3A, 0x8A));
        private static readonly Brush Outline = Frozen(Color.FromArgb(OutlineAlpha, 0xFF, 0xFF, 0xFF));
        // style 1's fill, and a point inside its block clear of the R and the corners, to recognise icons it drew
        private static readonly Color Style1Fill = Color.FromRgb(0xE5, 0x53, 0x3D);
        private const int Style1ProbeX = 85, Style1ProbeY = 110;
        private static readonly Brush PlainTile = Frozen(Color.FromRgb(0x2B, 0x2D, 0x31));
        private static readonly Typeface Letter = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal);

        // source null: the block on a plain dark tile. Returns PNG bytes, or null when the source cannot be read.
        public static byte[] Render(byte[] source)
        {
            if (source == null) return Draw(null);
            try
            {
                using (var stream = new MemoryStream(source))
                {
                    // DelayCreation with no cache reads only the headers here; pixels are decoded when drawn
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                    if (decoder.Frames.Count == 0 || decoder.Frames.Count > MaxFrames) return null;
                    // an icon file can hold several sizes: take the largest
                    var frame = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
                    if (!Acceptable(frame.PixelWidth, frame.PixelHeight)) return null;
                    // decode straight to about the output size rather than the full image
                    var scale = (double)Size / Math.Min(frame.PixelWidth, frame.PixelHeight);
                    return Draw(scale < 1 ? new TransformedBitmap(frame, new ScaleTransform(scale, scale)) : (BitmapSource)frame);
                }
            }
            catch (Exception)
            {
                // remote bytes: the decoders throw a range of types for formats they do not know or files they cannot read
                return null;
            }
        }

        // whether png is an icon style 1 drew: its size, and its block's red at a point the R and the corners never reach
        public static bool IsStyle1Badge(byte[] png)
        {
            try
            {
                using (var stream = new MemoryStream(png))
                {
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                    if (decoder.Frames.Count != 1) return false;
                    var frame = decoder.Frames[0];
                    if (frame.PixelWidth != Size || frame.PixelHeight != Size) return false;
                    var pixel = new byte[4];
                    new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(Style1ProbeX, Style1ProbeY, 1, 1), pixel, 4, 0);
                    return pixel[2] == Style1Fill.R && pixel[1] == Style1Fill.G && pixel[0] == Style1Fill.B && pixel[3] == 0xFF;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool Acceptable(int width, int height) =>
            width > 0 && height > 0 && width <= MaxSourceSide && height <= MaxSourceSide;

        private static byte[] Draw(BitmapSource image)
        {
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen())
            {
                var square = new Rect(0, 0, Size, Size);
                if (image == null) dc.DrawRectangle(PlainTile, null, square);
                else
                {
                    var scale = (double)Size / Math.Min(image.PixelWidth, image.PixelHeight);
                    var w = image.PixelWidth * scale;
                    var h = image.PixelHeight * scale;
                    dc.PushClip(new RectangleGeometry(square));
                    dc.DrawImage(image, new Rect((Size - w) / 2, (Size - h) / 2, w, h));
                    dc.Pop();
                }

                var side = Size * BlockFraction;
                var block = new Rect(Size - Inset - side, Size - Inset - side, side, side);
                var radius = side * CornerFraction;
                dc.DrawRoundedRectangle(BlockFill, new Pen(Outline, OutlineWidth), block, radius, radius);

                var text = new FormattedText("R", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Letter, side * LetterFraction, Brushes.White, 1.0);
                // centre the glyph's ink, not its line box, which carries space for accents and descenders
                var glyph = text.BuildGeometry(new Point(0, 0));
                var ink = glyph.Bounds;
                dc.PushTransform(new TranslateTransform(block.X + (side - ink.Width) / 2 - ink.X, block.Y + (side - ink.Height) / 2 - ink.Y));
                dc.DrawGeometry(Brushes.White, null, glyph);
                dc.Pop();
            }

            var bitmap = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var output = new MemoryStream())
            {
                encoder.Save(output);
                return output.ToArray();
            }
        }

        private static Brush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}

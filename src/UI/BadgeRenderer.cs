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
        // Tuning
        // Playnite shows icons from 16 to 64 px; 128 stays sharp at all of them
        private const int Size = 128;
        // about 38% of the width keeps the R readable at the 16-20 px list size
        private const double BlockFraction = 0.38;
        private const double CornerFraction = 0.2;
        private const double Inset = 3;
        // a dark ring so the block stands out on light icons
        private const double OutlineWidth = 2;
        private const double LetterFraction = 0.62;
        // a hostile or broken image could claim huge dimensions; real icons and covers are far smaller
        private const int MaxSourcePixels = 8192;

        private static readonly Brush BlockFill = Frozen(Color.FromRgb(0xE5, 0x53, 0x3D));
        private static readonly Brush Outline = Frozen(Color.FromRgb(0x1A, 0x1A, 0x1A));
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
                    // an icon file can hold several sizes: take the largest
                    var image = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
                        .Frames.OrderByDescending(f => f.PixelWidth).First();
                    if (image.PixelWidth > MaxSourcePixels || image.PixelHeight > MaxSourcePixels) return null;
                    return Draw(image);
                }
            }
            catch (Exception)
            {
                // remote bytes: the decoders throw a range of types for formats they do not know or files they cannot read
                return null;
            }
        }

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

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace RecompNite.Library
{
    // "<source>.png": the original console's 600x100 theme banner with the extension's icon (the sidebar's) at its right end
    public static class BannerComposer
    {
        private static readonly string[] Extensions = { ".png", ".jpg", ".jpeg" };

        // the theme's banner for the console: by specification id first, then by platform name; null for none
        public static string FindBase(IEnumerable<string> themeDirs, OriginPlatform platform) => FindBase(null, themeDirs, platform);

        // overrides: ThemeExtras' Banners folders (ByPlatformSpecId, ByPlatformName), a banner the player supplied; they win
        public static string FindBase(IEnumerable<string> overrides, IEnumerable<string> themeDirs, OriginPlatform platform)
        {
            foreach (var dir in (overrides ?? Enumerable.Empty<string>()).Where(d => d != null && Directory.Exists(d)))
            {
                var candidates = new List<string>();
                if (platform.SpecId != null) candidates.AddRange(Extensions.Select(x => Path.Combine(dir, "ByPlatformSpecId", platform.SpecId + x)));
                candidates.AddRange(Extensions.Select(x => Path.Combine(dir, "ByPlatformName", platform.Name + x)));
                var found = candidates.FirstOrDefault(File.Exists);
                if (found != null) return found;
            }
            foreach (var dir in themeDirs.Where(d => d != null && Directory.Exists(d)))
            {
                var banners = Path.Combine(dir, "Images", "Banners");
                var candidates = new List<string>();
                if (platform.SpecId != null) candidates.AddRange(Extensions.Select(x => Path.Combine(banners, "PlatformSpecId", platform.SpecId + x)));
                candidates.AddRange(Extensions.Select(x => Path.Combine(banners, "PlatformName", platform.Name + x)));
                var found = candidates.FirstOrDefault(File.Exists);
                if (found != null) return found;
            }
            return null;
        }

        // bump when the drawing changes: banners drawn by an older style are drawn again once.
        // 4: the extension's own icon (the one the sidebar shows), no plate under it
        public const int StyleVersion = 4;
        public const string StyleMarker = ".recompnite-banner-style";

        // the badge: a square right-aligned with padding, 86% of the banner's height, the same on every console
        public static Rectangle BadgeBox(int width, int height)
        {
            var side = (int)Math.Round(height * 0.86);
            var pad = Math.Max(2, height / 14);
            return new Rectangle(width - pad - side, (height - side) / 2, side, side);
        }

        // the icon inside the badge, centered, aspect kept, as large as fits
        public static Rectangle LogoBox(Rectangle badge, int logoWidth, int logoHeight)
        {
            var scale = Math.Min((double)badge.Width / logoWidth, (double)badge.Height / logoHeight);
            var w = Math.Max(1, (int)Math.Round(logoWidth * scale));
            var h = Math.Max(1, (int)Math.Round(logoHeight * scale));
            return new Rectangle(badge.X + (badge.Width - w) / 2, badge.Y + (badge.Height - h) / 2, w, h);
        }

        // the part of image that is not fully transparent; the whole image when it is all transparent
        public static Rectangle OpaqueBounds(Bitmap image)
        {
            int left = image.Width, top = image.Height, right = -1, bottom = -1;
            for (var y = 0; y < image.Height; y++)
                for (var x = 0; x < image.Width; x++)
                {
                    if (image.GetPixel(x, y).A == 0) continue;
                    left = Math.Min(left, x); right = Math.Max(right, x);
                    top = Math.Min(top, y); bottom = Math.Max(bottom, y);
                }
            return right < 0 ? new Rectangle(0, 0, image.Width, image.Height) : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        }

        // iconPath: the extension's icon.png, the sidebar's; drawn from its full resolution in one high-quality pass
        public static void Compose(string basePath, string iconPath, string outPath)
        {
            using (var src = LoadUnlocked(basePath))
            using (var icon = LoadUnlocked(iconPath))
            using (var canvas = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(canvas))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.DrawImage(src, 0, 0, src.Width, src.Height);
                    var crop = OpaqueBounds(icon);
                    var dest = LogoBox(BadgeBox(src.Width, src.Height), crop.Width, crop.Height);
                    using (var attributes = new ImageAttributes())
                    {
                        // keeps the scaled edge from blending with pixels outside the crop
                        attributes.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(icon, dest, crop.X, crop.Y, crop.Width, crop.Height, GraphicsUnit.Pixel, attributes);
                    }
                }
                Directory.CreateDirectory(Path.GetDirectoryName(outPath));
                var tmp = outPath + ".tmp";
                canvas.Save(tmp, ImageFormat.Png);
                if (File.Exists(outPath)) File.Delete(outPath);
                File.Move(tmp, outPath);
            }
        }

        // the style the banners in folder were drawn with; 1 for none recorded
        public static int ReadStyle(string folder)
        {
            try { return int.TryParse(File.ReadAllText(Path.Combine(folder, StyleMarker)).Trim(), out var v) ? v : 1; }
            catch (IOException) { return 1; } catch (UnauthorizedAccessException) { return 1; }
        }

        public static void WriteStyle(string folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, StyleMarker), StyleVersion.ToString());
        }

        // read into memory so the theme's file is not held open
        private static Bitmap LoadUnlocked(string path)
        {
            using (var ms = new MemoryStream(File.ReadAllBytes(path)))
            using (var img = Image.FromStream(ms))
                return new Bitmap(img);
        }
    }
}

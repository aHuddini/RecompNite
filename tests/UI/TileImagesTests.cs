using System;
using System.IO;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NUnit.Framework;
using RecompNite.Net;
using RecompNite.Tests.Net;
using RecompNite.UI;

namespace RecompNite.Tests.UI
{
    [TestFixture, Apartment(ApartmentState.STA)]
    public class TileImagesTests
    {
        private const string HashedCover = "https://recompstore.com/img/pc-game-cover-89d841c7.jpg";
        private string _dir;

        [SetUp]
        public void SetUp() => _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        // a cover-sized picture with detail in it, so the JPEG thumbnail has something to compress
        private static byte[] Cover()
        {
            const int w = 600, h = 900;
            var pixels = new byte[w * h * 4];
            new Random(1).NextBytes(pixels);
            for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4)));
            using (var ms = new MemoryStream()) { encoder.Save(ms); return ms.ToArray(); }
        }

        private TileImages Images(FakeHandler handler) =>
            new TileImages(new ImageFetcher(Path.Combine(_dir, "images"), handler, "RecompNite/test"),
                new Thumbnails(Path.Combine(_dir, "thumbs"), Path.Combine(_dir, "bundled")));

        [Test]
        public void Cover_PlaynitesOwnCopy_IsUsedWithoutDownloading()
        {
            Directory.CreateDirectory(_dir);
            var library = Path.Combine(_dir, "playnite-cover.png");
            File.WriteAllBytes(library, Cover());
            var handler = new FakeHandler();

            var image = Images(handler).CoverAsync(new[] { HashedCover }, library, 168, 252, () => true).Result;

            Assert.That(image, Is.Not.Null);
            Assert.That(handler.Requests, Is.Empty);
        }

        [Test]
        public void Cover_DownloadedOnce_KeptOnlyAsAMarkedThumbnail_FoundAgainAfterMemoryIsCleared()
        {
            var handler = new FakeHandler().Reply(Cover());
            var images = Images(handler);

            var first = images.CoverAsync(new[] { HashedCover }, null, 168, 252, () => true).Result;
            images.Clear();
            var again = images.CoverAsync(new[] { HashedCover }, null, 168, 252, () => true).Result;

            Assert.That(first, Is.Not.Null);
            Assert.That(again, Is.Not.Null);
            Assert.That(handler.Requests.Count, Is.EqualTo(1));
            Assert.That(Directory.Exists(Path.Combine(_dir, "images")), Is.False);
            var thumb = Path.Combine(_dir, "thumbs", Thumbnails.FileName(HashedCover));
            Assert.That(thumb, Does.EndWith(".i.jpg"));
            var decoded = BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(thumb)));
            Assert.That((decoded.PixelWidth, decoded.PixelHeight), Is.EqualTo((Thumbnails.Width, Thumbnails.Height)));
        }

        [Test]
        public void Cover_AddOnsCuratedThumbnail_IsUsedWithoutDownloading()
        {
            Directory.CreateDirectory(Path.Combine(_dir, "bundled"));
            File.WriteAllBytes(Path.Combine(_dir, "bundled", Thumbnails.FileName(HashedCover)), Thumbnails.Make(Cover()));
            var handler = new FakeHandler();

            var image = Images(handler).CoverAsync(new[] { HashedCover }, null, 168, 252, () => true).Result;

            Assert.That(image, Is.Not.Null);
            Assert.That(handler.Requests, Is.Empty);
            Assert.That(Directory.Exists(Path.Combine(_dir, "thumbs")), Is.False);
        }
    }
}

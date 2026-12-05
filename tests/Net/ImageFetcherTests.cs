using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using NUnit.Framework;
using RecompNite.Net;

namespace RecompNite.Tests.Net
{
    [TestFixture]
    public class ImageFetcherTests
    {
        private string _dir;

        [SetUp]
        public void SetUp() => _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        [Test]
        public void Fetch_PlainHttpIsNeverAsked_AndAnImageIsDownloadedOnce()
        {
            var handler = new FakeHandler().Reply(HttpStatusCode.OK, "png");
            var fetcher = new ImageFetcher(_dir, handler, "RecompNite/test");

            Assert.That(fetcher.FetchAsync("http://example.com/a.png", CancellationToken.None).Result, Is.Null);
            var first = fetcher.FetchAsync("https://example.com/a.png", CancellationToken.None).Result;
            var again = fetcher.FetchAsync("https://example.com/a.png", CancellationToken.None).Result;

            Assert.That(handler.Requests.Count, Is.EqualTo(1));
            Assert.That(handler.Requests[0].Headers.UserAgent.ToString(), Is.EqualTo("RecompNite/test"));
            Assert.That(again, Is.EqualTo(first));
        }

        [Test]
        public void Trim_DropsTheLeastRecentlyUsedPastTheCap_NotTheOldestWritten()
        {
            Directory.CreateDirectory(_dir);
            foreach (var (name, written, used) in new[] { ("old-but-read", 30, 1), ("mid", 20, 20), ("new", 2, 2) })
            {
                var path = Path.Combine(_dir, name);
                File.WriteAllBytes(path, new byte[100]);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-written));
                File.SetLastAccessTimeUtc(path, DateTime.UtcNow.AddHours(-used));
            }

            new ImageFetcher(_dir, new FakeHandler(), "RecompNite/test").Trim(250);

            Assert.That(Directory.GetFiles(_dir).Select(Path.GetFileName), Is.EquivalentTo(new[] { "old-but-read", "new" }));
        }
    }
}

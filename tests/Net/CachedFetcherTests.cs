using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using NUnit.Framework;
using RecompNite.Net;

namespace RecompNite.Tests.Net
{
    [TestFixture]
    public class CachedFetcherTests
    {
        private const string Url = "https://example.test/data.json";
        private const string Mirror = "https://mirror.test/data.json";
        private static readonly TimeSpan SixHours = TimeSpan.FromHours(6);

        private string _dir;
        private DateTime _now;
        private FakeHandler _handler;
        private CachedFetcher _fetcher;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "recompnite-tests-" + Guid.NewGuid().ToString("N"));
            _now = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
            _handler = new FakeHandler();
            _fetcher = new CachedFetcher(_dir, _handler, () => _now, "RecompNite/0.0.0-test");
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private FetchResult Get(bool force = false, Func<string, bool> isValid = null) =>
            _fetcher.GetAsync(Url, SixHours, force, CancellationToken.None, isValid).GetAwaiter().GetResult();

        [Test]
        public void Get_FreshCache_NoRequest()
        {
            _handler.Reply(HttpStatusCode.OK, "one", "\"v1\"");
            Get();
            _now += TimeSpan.FromHours(5);

            var r = Get();

            Assert.That(r.Body, Is.EqualTo("one"));
            Assert.That(r.FromCache, Is.True);
            Assert.That(r.Stale, Is.False);
            Assert.That(_handler.Requests.Count, Is.EqualTo(1));
        }

        [Test]
        public void Get_SendsUserAgent()
        {
            _handler.Reply(HttpStatusCode.OK, "one");
            Get();
            Assert.That(_handler.Requests.Single().Headers.UserAgent.ToString(), Is.EqualTo("RecompNite/0.0.0-test"));
        }

        [Test]
        public void Get_Expired_SendsIfNoneMatch_304UsesCache()
        {
            _handler.Reply(HttpStatusCode.OK, "one", "\"v1\"").Reply(HttpStatusCode.NotModified);
            Get();
            _now += TimeSpan.FromHours(7);

            var r = Get();

            Assert.That(r.Body, Is.EqualTo("one"));
            Assert.That(r.FromCache, Is.True);
            Assert.That(r.Stale, Is.False);
            Assert.That(_handler.Requests[1].Headers.IfNoneMatch.ToString(), Is.EqualTo("\"v1\""));

            // the 304 refreshed the clock, so an hour later nothing is sent
            _now += TimeSpan.FromHours(1);
            Get();
            Assert.That(_handler.Requests.Count, Is.EqualTo(2));
        }

        [Test]
        public void Get_Force_RequestsEvenWhenFresh()
        {
            _handler.Reply(HttpStatusCode.OK, "one").Reply(HttpStatusCode.OK, "two");
            Get();

            Assert.That(Get(force: true).Body, Is.EqualTo("two"));
        }

        [Test]
        public void Get_429_ReturnsStaleCache_AndBacksOff()
        {
            _handler.Reply(HttpStatusCode.OK, "one").Reply((HttpStatusCode)429).Reply(HttpStatusCode.OK, "two");
            Get();
            _now += TimeSpan.FromHours(7);

            var r = Get();
            Assert.That(r.Body, Is.EqualTo("one"));
            Assert.That(r.Stale, Is.True);

            _now += TimeSpan.FromSeconds(29);
            Assert.That(Get().Stale, Is.True);
            Assert.That(_handler.Requests.Count, Is.EqualTo(2), "no request inside the back-off");

            _now += TimeSpan.FromSeconds(2);
            var after = Get();
            Assert.That(after.Body, Is.EqualTo("two"));
            Assert.That(after.Stale, Is.False);
        }

        [Test]
        public void Get_RepeatedFailures_DoubleTheBackOff()
        {
            _handler.Reply(HttpStatusCode.OK, "one").Reply(HttpStatusCode.ServiceUnavailable)
                .Reply(HttpStatusCode.ServiceUnavailable).Reply(HttpStatusCode.OK, "two");
            Get();
            _now += TimeSpan.FromHours(7);
            Get();
            _now += TimeSpan.FromSeconds(31);
            Get();
            Assert.That(_handler.Requests.Count, Is.EqualTo(3));

            _now += TimeSpan.FromSeconds(31);
            Assert.That(Get().Stale, Is.True, "second back-off is 60 s");
            Assert.That(_handler.Requests.Count, Is.EqualTo(3));
        }

        [Test]
        public void Get_RetryAfter_ExtendsBackOff()
        {
            _handler.Reply(HttpStatusCode.OK, "one").Reply((HttpStatusCode)429, retryAfterSeconds: 600);
            Get();
            _now += TimeSpan.FromHours(7);
            Get();

            _now += TimeSpan.FromSeconds(300);
            Get();

            Assert.That(_handler.Requests.Count, Is.EqualTo(2));
        }

        [Test]
        public void Get_NetworkError_ReturnsStaleCache()
        {
            _handler.Reply(HttpStatusCode.OK, "one").Throw(new HttpRequestException("offline"));
            Get();
            _now += TimeSpan.FromHours(7);

            var r = Get();

            Assert.That(r.Body, Is.EqualTo("one"));
            Assert.That(r.Stale, Is.True);
        }

        [Test]
        public void Get_NoCacheAndOffline_Throws()
        {
            _handler.Throw(new HttpRequestException("offline"));

            Assert.Throws<FetchFailedException>(() => Get());
        }

        [Test]
        public void Get_404WithCache_ReturnsStaleWithoutBackingOff()
        {
            _handler.Reply(HttpStatusCode.OK, "one").Reply(HttpStatusCode.NotFound).Reply(HttpStatusCode.OK, "two");
            Get();
            _now += TimeSpan.FromHours(7);
            Assert.That(Get().Stale, Is.True);

            Assert.That(Get().Body, Is.EqualTo("two"));
        }

        [Test]
        public void Get_InvalidBody_KeepsPreviousCache()
        {
            _handler.Reply(HttpStatusCode.OK, "good").Reply(HttpStatusCode.OK, "<html>captive portal</html>");
            Func<string, bool> isValid = b => b == "good";
            Get(isValid: isValid);
            _now += TimeSpan.FromHours(7);

            var r = Get(isValid: isValid);

            Assert.That(r.Body, Is.EqualTo("good"));
            Assert.That(r.Stale, Is.True);

            // the bad body was not cached: a fetcher that never saw the failure still reads "good"
            var again = new CachedFetcher(_dir, new FakeHandler(), () => _now - TimeSpan.FromHours(7), "x");
            Assert.That(again.GetAsync(Url, SixHours, false, CancellationToken.None).GetAwaiter().GetResult().Body, Is.EqualTo("good"));
        }

        [Test]
        public void Get_InvalidBodyAndNoCache_Throws()
        {
            _handler.Reply(HttpStatusCode.OK, "nope");

            Assert.Throws<FetchFailedException>(() => Get(isValid: b => false));
        }

        [Test]
        public void Get_SourceAnswers_TheMirrorIsNeverAsked()
        {
            _handler.Reply(HttpStatusCode.OK, "one");

            var r = _fetcher.GetAsync(new[] { Url, Mirror }, SixHours, true, CancellationToken.None).GetAwaiter().GetResult();

            Assert.That(r.Source, Is.EqualTo(Url));
            Assert.That(_handler.Requests.Count, Is.EqualTo(1));
        }

        [Test]
        public void Get_SourceFails_MirrorServesAndIsCached_ItsETagGoesOnlyToTheMirror()
        {
            _handler.Reply(HttpStatusCode.InternalServerError).Reply(HttpStatusCode.OK, "mirrored", "\"m1\"");
            var first = _fetcher.GetAsync(new[] { Url, Mirror }, SixHours, false, CancellationToken.None).GetAwaiter().GetResult();
            Assert.That(first.Body, Is.EqualTo("mirrored"));
            Assert.That(first.Source, Is.EqualTo(Mirror));

            _now += TimeSpan.FromHours(7);
            _handler.Reply(HttpStatusCode.OK, "fresh");
            var second = _fetcher.GetAsync(new[] { Url, Mirror }, SixHours, false, CancellationToken.None).GetAwaiter().GetResult();

            Assert.That(second.Body, Is.EqualTo("fresh"));
            Assert.That(_handler.Requests[2].RequestUri.AbsoluteUri, Is.EqualTo(Url));
            Assert.That(_handler.Requests[2].Headers.Contains("If-None-Match"), Is.False);
        }

        [Test]
        public void Get_LeftoverTempFiles_AreIgnoredAndReplaced()
        {
            _handler.Reply(HttpStatusCode.OK, "one").Reply(HttpStatusCode.OK, "two");
            Get();
            foreach (var f in Directory.GetFiles(_dir)) File.WriteAllText(f + ".tmp", "half-writ");

            Assert.That(Get().Body, Is.EqualTo("one"));
            Assert.That(Get(force: true).Body, Is.EqualTo("two"));
            Assert.That(Get().Body, Is.EqualTo("two"));
            Assert.That(Directory.GetFiles(_dir, "*.tmp"), Is.Empty);
        }
    }
}

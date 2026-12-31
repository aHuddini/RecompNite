using System.Linq;
using System;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class PortReleaseTests
    {
        [Test]
        public void Author_TheCatalogsOnOneLine_ElseTheRepoOwner()
        {
            Assert.That(PortRelease.Author(new RlApp { Author = "  Gi Z\ncesi ", Repo = "x/y" }), Is.EqualTo("Gi Z cesi"));
            Assert.That(PortRelease.Author(new RlApp { Author = " ", Repo = "GiZcesi/OpenTricky" }), Is.EqualTo("GiZcesi"));
            Assert.That(PortRelease.Author(new RlApp { Repo = "../x" }), Is.Null);
            Assert.That(PortRelease.Author(new RlApp { Author = new string('a', 100) }).Length, Is.EqualTo(60));
        }

        [Test]
        public void Facts_FirstLatestAndCount_FromTheCatalog()
        {
            var app = new RlApp { First = "2026-10-04", Tag = "v0.1.6", Version = "0.1.6", ReleasedAt = "2026-11-13T23:17:52Z", Released = "2026-11-13", Releases = 7 };

            Assert.That(PortRelease.Facts(app), Is.EqualTo("First release 2026-10-04 · Latest v0.1.6 on 2026-11-13 · 7 releases"));
        }

        [Test]
        public void Tiles_StarsLatestFirst_LeavingOutWhatTheCatalogLacks()
        {
            var app = new RlApp { Stars = 2581, First = "2024-05-27", Tag = "5.0.1", Released = "2026-08-25" };

            Assert.That(PortRelease.Tiles(app).Select(t => t.Label + ": " + t.Value),
                Is.EqualTo(new[] { "Stars: " + 2581.ToString("N0"), "Latest: 5.0.1 · 2026-08-25", "First release: 2024-05-27" }));
            Assert.That(PortRelease.Tiles(new RlApp { Released = "2026-08-25" }).Single().Value, Is.EqualTo("2026-08-25"));
            Assert.That(PortRelease.Tiles(new RlApp()), Is.Empty);
        }

        [Test]
        public void Facts_LeavesOutWhatTheCatalogLacks()
        {
            Assert.That(PortRelease.Facts(new RlApp { Version = "1.2", Releases = 1 }), Is.EqualTo("Latest 1.2 · 1 release"));
            Assert.That(PortRelease.Facts(new RlApp { Released = "2026-11-13" }), Is.EqualTo("Latest release on 2026-11-13"));
            Assert.That(PortRelease.Facts(new RlApp { First = "not a date" }), Is.Empty);
        }

        [Test]
        public void Latest_IsUtc_ReleasedAtBeforeTheDay()
        {
            Assert.That(PortRelease.Latest(new RlApp { ReleasedAt = "2026-11-13T23:17:52Z", Released = "2026-11-12" }),
                Is.EqualTo(new DateTime(2026, 11, 13, 23, 17, 52, DateTimeKind.Utc)));
            Assert.That(PortRelease.Latest(new RlApp { Released = "2026-11-12" }), Is.EqualTo(new DateTime(2026, 11, 12)));
            Assert.That(PortRelease.Latest(new RlApp()), Is.Null);
        }
    }
}

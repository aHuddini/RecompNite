using System.IO;
using NUnit.Framework;
using RecompNite.Catalog;

namespace RecompNite.Tests.Catalog
{
    [TestFixture]
    public class PlatformLabelTests
    {
        private static RlCatalog With(string labels) => CatalogParser.Parse("{\"catalogVersion\":1,\"apps\":[],\"labels\":" + labels + "}");

        [Test]
        public void Labels_HttpsOnRecompstore_WithTheirAspect()
        {
            var catalog = With("{\"n64\":{\"src\":\"https://recompstore.com/media/label-n64-48e09da5d9.png\",\"s\":1,\"y\":0,\"a\":5.7692,\"h\":0.1156,\"push\":true}}");

            var n64 = catalog.LabelFor("N64");

            Assert.That(n64.Url, Is.EqualTo("https://recompstore.com/media/label-n64-48e09da5d9.png"));
            Assert.That(n64.Aspect, Is.EqualTo(5.7692));
            Assert.That(n64.Push, Is.True);
            Assert.That(n64.Top, Is.EqualTo(0));
        }

        [Test]
        public void Labels_PushOnlyWhenTrue_TopOnlyAsAFraction()
        {
            var catalog = With("{" +
                "\"over\":{\"src\":\"https://recompstore.com/a.png\",\"a\":5,\"y\":0.05,\"push\":false}," +
                "\"text\":{\"src\":\"https://recompstore.com/b.png\",\"a\":5,\"y\":\"0.05\",\"push\":\"true\"}," +
                "\"far\":{\"src\":\"https://recompstore.com/c.png\",\"a\":5,\"y\":1.5}," +
                "\"up\":{\"src\":\"https://recompstore.com/d.png\",\"a\":5,\"y\":-0.1}}");

            Assert.That((catalog.LabelFor("over").Push, catalog.LabelFor("over").Top), Is.EqualTo((false, 0.05)));
            Assert.That((catalog.LabelFor("text").Push, catalog.LabelFor("text").Top), Is.EqualTo((false, 0.0)));
            Assert.That(catalog.LabelFor("far").Top, Is.EqualTo(0));
            Assert.That(catalog.LabelFor("up").Top, Is.EqualTo(0));
        }

        [Test]
        public void Labels_AnySrcNotHttpsOnRecompstore_OrABadAspect_IsLeftOut()
        {
            var catalog = With("{" +
                "\"a\":{\"src\":\"http://recompstore.com/media/a.png\",\"a\":5}," +
                "\"b\":{\"src\":\"https://evil.example/media/b.png\",\"a\":5}," +
                "\"c\":{\"src\":\"https://recompstore.com.evil.example/c.png\",\"a\":5}," +
                "\"d\":{\"src\":\"https://recompstore.com/media/d.png\"}," +
                "\"e\":{\"src\":\"https://recompstore.com/media/e.png\",\"a\":\"wide\"}," +
                "\"f\":{\"src\":\"https://recompstore.com/media/f.png\",\"a\":0}," +
                "\"g\":{\"src\":\"https://recompstore.com/media/g.png\",\"a\":500}," +
                "\"h\":\"https://recompstore.com/media/h.png\"," +
                "\"ok\":{\"src\":\"https://media.recompstore.com/ok.png\",\"a\":4}}");

            Assert.That(catalog.Labels.Keys, Is.EquivalentTo(new[] { "ok" }));
        }

        [Test]
        public void LabelFor_AnOriginWithout_IsNull_AsIsACatalogWithNoLabels()
        {
            Assert.That(With("{\"n64\":{\"src\":\"https://recompstore.com/n64.png\",\"a\":5}}").LabelFor("arcade"), Is.Null);
            Assert.That(CatalogParser.Parse("{\"catalogVersion\":1,\"apps\":[]}").LabelFor("n64"), Is.Null);
            Assert.That(With("[]").LabelFor(null), Is.Null);
        }

        [Test]
        public void WithOwn_AddsOwnStripsOnlyWhereTheCatalogHasNone()
        {
            var dir = Path.Combine(Path.GetTempPath(), "recompnite-strips-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllBytes(Path.Combine(dir, "dc.png"), new byte[0]);
                File.WriteAllBytes(Path.Combine(dir, "N64.png"), new byte[0]);
                var catalog = With("{\"n64\":{\"src\":\"https://recompstore.com/n64.png\",\"a\":5}}");

                var all = PlatformLabel.WithOwn(catalog.Labels, dir);

                Assert.That(all["n64"].Url, Is.EqualTo("https://recompstore.com/n64.png"));
                Assert.That(all["n64"].File, Is.Null);
                Assert.That(all["DC"].File, Is.EqualTo(Path.Combine(dir, "dc.png")));
                Assert.That((all["dc"].Push, all["dc"].Aspect), Is.EqualTo((true, 600.0 / 104)));
                Assert.That(PlatformLabel.WithOwn(catalog.Labels, Path.Combine(dir, "missing")).Keys, Is.EquivalentTo(new[] { "n64" }));
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}

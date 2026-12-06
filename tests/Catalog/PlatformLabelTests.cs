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
    }
}

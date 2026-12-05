using System.IO;
using System.Linq;
using NUnit.Framework;
using RecompNite.Net;

namespace RecompNite.Tests.Net
{
    [TestFixture]
    public class IgdbTests
    {
        private static string Reply1030() =>
            File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "igdb-1030.json"));

        [Test]
        public void Images_MajorasMask_ScreenshotsInOrder_NotArtworks()
        {
            var images = Igdb.Images(Reply1030());

            Assert.That(images.Select(i => i.Id), Is.EqualTo(new[] { "sckeax", "sckeay", "sckeaz", "sckeb0" }));
            Assert.That(images[0].Height, Is.EqualTo(240));
            Assert.That(Igdb.IsGame(Reply1030()), Is.True);
        }

        [Test]
        public void Images_IdsThatAreNotPlainNamesAreDropped()
        {
            const string reply = "{\"data\":{\"screenshots_expanded\":[{\"image_id\":\"../x\"},{\"image_id\":\"a b\"},{\"image_id\":null}," +
                "{\"url\":\"//evil.example/t_thumb/x.jpg\"},{\"image_id\":\"ok_1-2\",\"height\":2160},{\"image_id\":\"ok_1-2\"}]}}";

            var images = Igdb.Images(reply);

            Assert.That(images.Select(i => (i.Id, i.Height)), Is.EqualTo(new[] { ("ok_1-2", 2160) }));
        }

        [Test]
        public void Images_NoScreenshots_ArtworksInstead()
        {
            const string reply = "{\"data\":{\"screenshots_expanded\":[],\"artworks_expanded\":[{\"image_id\":\"art1\",\"height\":600}]}}";

            Assert.That(Igdb.Images(reply).Select(i => i.Id), Is.EqualTo(new[] { "art1" }));
        }

        [TestCase("{\"error\":\"Game not found\"}")]
        [TestCase("{\"data\":null}")]
        [TestCase("<html>busy</html>")]
        [TestCase("")]
        [TestCase(null)]
        public void Images_AnErrorOrUnreadableReply_IsNothing_AndNotAGame(string reply)
        {
            Assert.That(Igdb.Images(reply), Is.Empty);
            Assert.That(Igdb.IsGame(reply), Is.False);
        }

        [Test]
        public void Endpoint_FromPlaynitesIgdbAddOn_HttpsOnly_ElseTheDefault()
        {
            Assert.That(Igdb.Endpoint("{\"BackendEndpoint\": \"https://api3.playnite.link/api\"}"), Is.EqualTo("https://api3.playnite.link/api/"));
            Assert.That(Igdb.Endpoint("{\"BackendEndpoint\": \"http://api3.playnite.link/api/\"}"), Is.EqualTo(Igdb.DefaultEndpoint));
            Assert.That(Igdb.Endpoint("{\"BackendEndpoint\": 5}"), Is.EqualTo(Igdb.DefaultEndpoint));
            Assert.That(Igdb.Endpoint("not json"), Is.EqualTo(Igdb.DefaultEndpoint));
            Assert.That(Igdb.Endpoint(null), Is.EqualTo(Igdb.DefaultEndpoint));
            Assert.That(Igdb.DefaultEndpoint, Is.EqualTo("https://api2.playnite.link/api/"));
        }

        [Test]
        public void ReadEndpoint_NoIgdbAddOnInstalled_TheDefault()
        {
            Assert.That(Igdb.ReadEndpoint(Path.Combine(TestContext.CurrentContext.WorkDirectory, "no-playnite-here")), Is.EqualTo(Igdb.DefaultEndpoint));
        }

        [Test]
        public void Urls_BuiltFromTheId_OnIgdbsImageHost()
        {
            Assert.That(Igdb.GameUrl("https://api2.playnite.link/api/", 1030), Is.EqualTo("https://api2.playnite.link/api/igdb/game/1030"));
            Assert.That(Igdb.ThumbUrl("sckeax"), Is.EqualTo("https://images.igdb.com/igdb/image/upload/t_screenshot_med/sckeax.jpg"));
            Assert.That(Igdb.LargeUrl(new IgdbImage("sckeax", 240)), Is.EqualTo("https://images.igdb.com/igdb/image/upload/t_screenshot_big/sckeax.jpg"));
            Assert.That(Igdb.LargeUrl(new IgdbImage("big", 2160)), Is.EqualTo("https://images.igdb.com/igdb/image/upload/t_1080p/big.jpg"));
        }
    }
}

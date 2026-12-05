using NUnit.Framework;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class ReadmeImagesTests
    {
        private const string Repo = "Owner/Port";
        private const string Raw = "https://raw.githubusercontent.com/Owner/Port/HEAD/";

        [Test]
        public void Extract_MarkdownAndHtml_InOrder_RelativePathsInTheRepo()
        {
            const string readme = "# Port\n" +
                "![Title screen](docs/title.png)\n" +
                "<p><img width=\"600\" src=\"./docs/menu.jpg\" alt=\"menu\"></p>\n" +
                "![Root](/media/root.png \"a title\")\n" +
                "<IMG SRC='https://user-images.githubusercontent.com/1/abc.png'>\n" +
                "![blob](https://github.com/Owner/Port/blob/main/shot.png?raw=true)\n" +
                "![angle](<docs/with space.png>)";

            Assert.That(ReadmeImages.Extract(readme, Repo), Is.EqualTo(new[]
            {
                Raw + "docs/title.png", Raw + "docs/menu.jpg", Raw + "media/root.png",
                "https://user-images.githubusercontent.com/1/abc.png", "https://github.com/Owner/Port/raw/main/shot.png?raw=true"
            }));
        }

        [Test]
        public void Extract_LeavesOutBadgesSvgsPlainHttpAndDataUris()
        {
            const string readme =
                "[![Discord](https://discordapp.com/api/guilds/1/widget.png?style=banner2 'N64 Recomp')](https://discord.gg/x)\n" +
                "![build](https://img.shields.io/github/actions/workflow/status/o/r/ci.yml)\n" +
                "![ci](https://github.com/Owner/Port/actions/workflows/ci.yml/badge.svg)\n" +
                "![logo](docs/logo.svg)\n" +
                "![kofi](https://storage.ko-fi.com/cdn/kofi2.png)\n" +
                "![plain](http://example.com/shot.png)\n" +
                "![elsewhere](https://example.com/shot.png)\n" +
                "<img src=\"https://192.168.1.1/admin.png\">\n" +
                "<img src=\"data:image/png;base64,AAAA\">\n" +
                "![shot](docs/shot.png)";

            Assert.That(ReadmeImages.Extract(readme, Repo), Is.EqualTo(new[] { Raw + "docs/shot.png" }));
        }

        [Test]
        public void Extract_AHostileReadme_GivesNothingInsteadOfHanging()
        {
            var unclosed = string.Concat(System.Linq.Enumerable.Repeat("<img a ", 20000));
            var watch = System.Diagnostics.Stopwatch.StartNew();

            Assert.That(ReadmeImages.Extract(unclosed, Repo), Is.Empty);
            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(2));
        }

        [Test]
        public void Extract_SameImageOnce_AtMostEight_NothingForABadRepo()
        {
            var readme = "![a](a.png) ![a again](a.png)";
            for (var i = 0; i < 12; i++) readme += " ![s](s" + i + ".png)";

            var images = ReadmeImages.Extract(readme, Repo);

            Assert.That(images.Count, Is.EqualTo(ReadmeImages.MaxImages));
            Assert.That(images[0], Is.EqualTo(Raw + "a.png"));
            Assert.That(images[1], Is.EqualTo(Raw + "s0.png"));
            Assert.That(ReadmeImages.Extract(readme, "../etc"), Is.Empty);
            Assert.That(ReadmeImages.ReadmeUrls("not a repo"), Is.Null);
            Assert.That(ReadmeImages.ReadmeUrls(Repo)[0], Is.EqualTo(Raw + "README.md"));
        }
    }
}

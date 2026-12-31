using System.Linq;
using NUnit.Framework;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class ReleaseNotesTests
    {
        [Test]
        public void Excerpt_GitHubsGeneratedNotes_HeadingsLinksAndUrlsOut()
        {
            var body = "## What's Changed\r\n" +
                       "* Fixed the **title screen** crash by @someone in https://github.com/a/b/pull/12\r\n" +
                       "\r\n\r\n" +
                       "- Added [widescreen](https://example.com/ws) support\n" +
                       "**Full Changelog**: https://github.com/a/b/compare/v1...v2";

            Assert.That(ReleaseNotes.Excerpt(body), Is.EqualTo("• Fixed the title screen crash by @someone\n• Added widescreen support"));
        }

        [Test]
        public void Excerpt_ImagesHtmlAndCodeOut_BlankLinesCollapsed()
        {
            var body = "![shot](https://x/y.png)\n<img src=\"a.png\"/>\n<!-- a\ncomment -->\n<p align=\"center\">Faster <b>loading</b></p>\n\n\n" +
                       "```\ncode here\n```\n> Quoted `fix`\n---\nThird";

            Assert.That(ReleaseNotes.Excerpt(body), Is.EqualTo("Faster loading\nQuoted fix\nThird"));
        }

        // 2 Ship 2 Harkinian's download buttons: tags spanning lines, their addresses inside the quotes
        [Test]
        public void Excerpt_HtmlBlocksAcrossLines_LeaveNothingBehind()
        {
            var body = "# Download\n<a href=\"https://github.com/o/r/releases/download/5.0.1/Win64.zip\">\n  <picture>\n" +
                       "    <source media=\"(prefers-color-scheme: dark)\" srcset=\"https://github.com/o/r/assets/1/a\">\n" +
                       "    <img alt=\"Windows\"\n      src=\"https://github.com/o/r/assets/1/b\">\n  </picture>\n</a>\n\n" +
                       "## Tweaks\n- Don't skip moon crash cutscene\n- 3 < 4 and <3 stay\n- See <https://example.com/notes>";

            Assert.That(ReleaseNotes.Excerpt(body), Is.EqualTo("• Don't skip moon crash cutscene\n• 3 < 4 and <3 stay\n• See"));
        }

        [Test]
        public void Excerpt_UnclosedTags_StayText_InOneScan()
        {
            Assert.That(ReleaseNotes.Excerpt("Fixed <b crash"), Is.EqualTo("Fixed <b crash"));
            Assert.That(ReleaseNotes.Excerpt(string.Concat(Enumerable.Repeat("<a", 8000))), Is.EqualTo(string.Concat(Enumerable.Repeat("<a", 8000)).Substring(0, ReleaseNotes.MaxChars - 1) + "…"));
        }

        [Test]
        public void Excerpt_ALongBody_FirstThreeLines_Capped()
        {
            var body = string.Join("\n", Enumerable.Range(1, 200).Select(i => "Line " + i + " " + new string('x', 150)));

            var excerpt = ReleaseNotes.Excerpt(body);

            Assert.That(excerpt, Does.StartWith("Line 1 ").And.Not.Contain("Line 3"));
            Assert.That(excerpt.Length, Is.LessThanOrEqualTo(ReleaseNotes.MaxChars));
            Assert.That(excerpt, Does.EndWith("…"));
        }

        // a release body is whatever the repo's owner wrote, up to GitHub's ~125 KB: none of it can stall the panel
        [Test]
        public void Excerpt_AnUnclosedCommentAgainAndAgain_IsEmpty_Quickly()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();

            var excerpt = ReleaseNotes.Excerpt(string.Concat(Enumerable.Repeat("<!-- ", 20000)));

            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(2));
            Assert.That(excerpt, Is.Null);
        }

        [Test]
        public void Excerpt_AnUnclosedEmphasisAgainAndAgain_Quickly()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();

            ReleaseNotes.Excerpt(string.Concat(Enumerable.Repeat("*a ", 20000)));

            Assert.That(watch.Elapsed.TotalSeconds, Is.LessThan(2));
        }

        [Test]
        public void Excerpt_NothingLeft_IsNull()
        {
            Assert.That(ReleaseNotes.Excerpt(null), Is.Null);
            Assert.That(ReleaseNotes.Excerpt("  \n\n"), Is.Null);
            Assert.That(ReleaseNotes.Excerpt("# Only a heading\n![](a.png)"), Is.Null);
        }
    }
}

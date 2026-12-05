using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class IconBadgePlanTests
    {
        private const int Style = 2;
        private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid(), D = Guid.NewGuid();
        private static readonly Dictionary<Guid, BadgeRecord> None = new Dictionary<Guid, BadgeRecord>();

        private static IReadOnlyList<Guid> Ids(IEnumerable<(Guid Id, IReadOnlyList<string> Sources)> plan) => plan.Select(p => p.Id).ToList();

        [Test]
        public void Plan_TriesIconThenCover_DropsUnsafeLinks_SameImageOnce()
        {
            var plan = IconBadgePlan.Plan(new[]
            {
                (A, "https://x/icon.png", "https://x/cover.png", "https://x/icon.png"),
                (B, "http://x/plain-http.png", "https://x/cover-only.png", null),
                (C, "", null, null),
                (D, "https://x/art.png", "https://x/art.png", null)
            }, None, Style, _ => false);

            Assert.That(plan[0].Sources, Is.EqualTo(new[] { "https://x/icon.png", "https://x/cover.png" }));
            Assert.That(plan[1].Sources, Is.EqualTo(new[] { "https://x/cover-only.png" }));
            Assert.That(plan[2].Sources, Is.Empty);
            Assert.That(plan[3].Sources, Is.EqualTo(new[] { "https://x/art.png" }));
        }

        [Test]
        public void Plan_FirstBadge_StartsFromPlayniteOwnIconFile_ARedoFromTheCatalog()
        {
            var badged = new Dictionary<Guid, BadgeRecord> { [B] = new BadgeRecord { Style = 1, File = @"b\ours.png" } };

            var plan = IconBadgePlan.Plan(new[]
            {
                (A, "https://x/a.png", (string)null, @"a\icon.png"),
                (B, "https://x/b.png", (string)null, @"b\ours.png"),
                (C, "https://x/c.png", (string)null, @"C:\Pictures\c.png")
            }, badged, Style, _ => false);

            Assert.That(plan[0].Sources, Is.EqualTo(new[] { @"a\icon.png", "https://x/a.png" }));
            Assert.That(plan[1].Sources, Is.EqualTo(new[] { "https://x/b.png" }));
            Assert.That(plan[2].Sources, Is.EqualTo(new[] { "https://x/c.png" }));
        }

        [Test]
        public void Plan_OlderStyle_IsRedoneOnlyWhileTheIconIsStillRecompNitesFile()
        {
            var badged = new Dictionary<Guid, BadgeRecord>
            {
                [A] = new BadgeRecord { Style = 1, File = "a/ours.png" },
                [B] = new BadgeRecord { Style = 1, File = "b/ours.png" },
                [C] = new BadgeRecord { Style = Style, File = "c/ours.png" }
            };

            var plan = IconBadgePlan.Plan(new[]
            {
                (A, "https://x/a.png", (string)null, "a/ours.png"),
                (B, "https://x/b.png", (string)null, "b/players.png"),
                (C, "https://x/c.png", (string)null, "c/ours.png")
            }, badged, Style, _ => true);

            Assert.That(Ids(plan), Is.EqualTo(new[] { A }));
        }

        [Test]
        public void Plan_FirstVersionRecordWithoutFile_AsksWhetherTheIconIsStillTheOldBadge()
        {
            var badged = new Dictionary<Guid, BadgeRecord> { [A] = new BadgeRecord(), [B] = new BadgeRecord() };

            var plan = IconBadgePlan.Plan(new[]
            {
                (A, "https://x/a.png", (string)null, "a/red.png"),
                (B, "https://x/b.png", (string)null, "b/players.png")
            }, badged, Style, icon => icon == "a/red.png");

            Assert.That(Ids(plan), Is.EqualTo(new[] { A }));
        }

        [Test]
        public void ParseMap_ReadsFirstVersionLinksAsStyleOne_AndCurrentRecords()
        {
            var map = IconBadgePlan.ParseMap("{\"" + A + "\":\"https://x/a.png\",\"" + B + "\":{\"source\":\"\",\"style\":2,\"file\":\"b/f.png\"}}");

            Assert.That(map[A].Source, Is.EqualTo("https://x/a.png"));
            Assert.That(map[A].Style, Is.EqualTo(1));
            Assert.That(map[A].File, Is.Null);
            Assert.That(map[B].Style, Is.EqualTo(2));
            Assert.That(map[B].File, Is.EqualTo("b/f.png"));
        }
    }
}

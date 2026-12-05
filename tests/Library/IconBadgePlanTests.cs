using System;
using System.Linq;
using NUnit.Framework;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class IconBadgePlanTests
    {
        private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid(), D = Guid.NewGuid();

        [Test]
        public void Plan_SkipsBadgedGames_TriesIconThenCover_DropsUnsafeLinks()
        {
            var plan = IconBadgePlan.Plan(new[]
            {
                (A, "https://x/icon.png", "https://x/cover.png"),
                (B, "https://x/done.png", null),
                (C, "http://x/plain-http.png", "https://x/cover-only.png"),
                (D, "", null)
            }, new[] { B });

            Assert.That(plan.Select(p => p.Id), Is.EqualTo(new[] { A, C, D }));
            Assert.That(plan[0].Sources, Is.EqualTo(new[] { "https://x/icon.png", "https://x/cover.png" }));
            Assert.That(plan[1].Sources, Is.EqualTo(new[] { "https://x/cover-only.png" }));
            Assert.That(plan[2].Sources, Is.Empty);
        }

        [Test]
        public void Plan_SameImageForIconAndCover_IsTriedOnce()
        {
            var plan = IconBadgePlan.Plan(new[] { (A, "https://x/art.png", "https://x/art.png") }, new Guid[0]);

            Assert.That(plan[0].Sources, Is.EqualTo(new[] { "https://x/art.png" }));
        }
    }
}

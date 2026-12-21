using System;
using System.Collections.Generic;
using NUnit.Framework;
using RecompNite.Library;

namespace RecompNite.Tests.Library
{
    [TestFixture]
    public class OriginBrandingTests
    {
        [TestCase("switch2", "nintendo_switch2", "Nintendo Switch 2")]
        [TestCase("switch", "nintendo_switch", "Nintendo Switch")]
        [TestCase("PS2", "sony_playstation2", "Sony PlayStation 2")]
        [TestCase("n64", "nintendo_64", "Nintendo 64")]
        [TestCase("xseries", "xbox_series", "Microsoft Xbox Series")]
        [TestCase("x360", "xbox360", "Microsoft Xbox 360")]
        public void Resolve_KnownOrigin_UsesPlayniteSpecAndName(string origin, string spec, string name)
        {
            var p = OriginBranding.Resolve(origin);

            Assert.That(p.SpecId, Is.EqualTo(spec));
            Assert.That(p.Name, Is.EqualTo(name));
            Assert.That(p.SourceName, Is.EqualTo("Recomp " + name));
        }

        [Test]
        public void Resolve_UnknownOrigin_FallsBackToItsShortName()
        {
            var p = OriginBranding.Resolve("arcade");

            Assert.That(p.SpecId, Is.Null);
            Assert.That(p.SourceName, Is.EqualTo("Recomp Arcade"));
            Assert.That(OriginBranding.Resolve("neogeo").Name, Is.EqualTo("NEOGEO"));
        }

        [TestCase(null)]
        [TestCase(" ")]
        public void Resolve_NoOrigin_IsNull(string origin)
        {
            Assert.That(OriginBranding.Resolve(origin), Is.Null);
        }

        private static readonly Guid Source = Guid.NewGuid(), Origin = Guid.NewGuid(), Pc = Guid.NewGuid(), Tag = Guid.NewGuid(), Other = Guid.NewGuid();

        [Test]
        public void Plan_NewGame_SetsSourcePlatformsInOrderAndAddsTag()
        {
            var plan = OriginBranding.Plan(Guid.NewGuid(), new List<Guid> { Origin }, new List<Guid> { Other }, Source, Origin, Pc, Tag);

            Assert.That(plan.Changed, Is.True);
            Assert.That(plan.SourceId, Is.EqualTo(Source));
            Assert.That(plan.PlatformIds, Is.EqualTo(new[] { Origin, Pc }));
            Assert.That(plan.TagIds, Is.EqualTo(new[] { Other, Tag }));
        }

        [Test]
        public void Plan_NullLists_AreFilled()
        {
            var plan = OriginBranding.Plan(Guid.Empty, null, null, Source, Origin, Pc, Tag);

            Assert.That(plan.Changed, Is.True);
            Assert.That(plan.TagIds, Is.EqualTo(new[] { Tag }));
        }

        [Test]
        public void Plan_AppliedTwice_SecondChangesNothing()
        {
            var first = OriginBranding.Plan(Guid.Empty, null, new List<Guid> { Other }, Source, Origin, Pc, Tag);
            var second = OriginBranding.Plan(first.SourceId, first.PlatformIds, first.TagIds, Source, Origin, Pc, Tag);

            Assert.That(second.Changed, Is.False);
            Assert.That(second.TagIds, Is.EqualTo(new[] { Other, Tag }));
        }

        [Test]
        public void Plan_WrongOrder_IsFixed()
        {
            var plan = OriginBranding.Plan(Source, new List<Guid> { Pc, Origin }, new List<Guid> { Tag }, Source, Origin, Pc, Tag);

            Assert.That(plan.Changed, Is.True);
            Assert.That(plan.PlatformIds, Is.EqualTo(new[] { Origin, Pc }));
        }

        [Test]
        public void FileName_DropsCharactersWindowsRefuses()
        {
            Assert.That(OriginBranding.FileName("Recomp PC (Windows)"), Is.EqualTo("Recomp PC (Windows).png"));
            Assert.That(OriginBranding.FileName("Recomp A/B"), Is.EqualTo("Recomp AB.png"));
        }

        [Test]
        public void Badge_IsASquare_RightAligned_86PercentHigh()
        {
            var badge = BannerComposer.BadgeBox(600, 100);

            Assert.That(badge.Height, Is.EqualTo(86));
            Assert.That(badge.Width, Is.EqualTo(86));
            Assert.That(badge.Right, Is.EqualTo(593));
            Assert.That(badge.Top, Is.EqualTo(7));
            var logo = BannerComposer.LogoBox(badge, 224, 212);
            Assert.That(badge.Contains(logo), Is.True);
            Assert.That(logo.Width, Is.EqualTo(86));
        }

        [Test]
        public void Compose_PutsTheIconUnscaledInColour_NoPlate()
        {
            var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rn-compose-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                var basePath = System.IO.Path.Combine(dir, "base.png");
                var iconPath = System.IO.Path.Combine(dir, "icon.png");
                var outPath = System.IO.Path.Combine(dir, "out", "Recomp N64.png");
                using (var b = new System.Drawing.Bitmap(600, 100))
                using (var g = System.Drawing.Graphics.FromImage(b))
                {
                    g.Clear(System.Drawing.Color.Red);
                    b.Save(basePath, System.Drawing.Imaging.ImageFormat.Png);
                }
                // a blue square with a transparent margin, like icon.png
                using (var i = new System.Drawing.Bitmap(256, 256))
                using (var g = System.Drawing.Graphics.FromImage(i))
                {
                    g.Clear(System.Drawing.Color.Transparent);
                    g.FillRectangle(System.Drawing.Brushes.Blue, 16, 16, 224, 224);
                    i.Save(iconPath, System.Drawing.Imaging.ImageFormat.Png);
                }

                BannerComposer.Compose(basePath, iconPath, outPath);

                using (var result = new System.Drawing.Bitmap(outPath))
                {
                    var badge = BannerComposer.BadgeBox(600, 100);
                    var middle = result.GetPixel(badge.X + badge.Width / 2, badge.Y + badge.Height / 2);
                    Assert.That(middle.ToArgb(), Is.EqualTo(System.Drawing.Color.Blue.ToArgb()));
                    // the margin was cropped: the icon reaches the badge's edges, and the banner shows around it
                    Assert.That(result.GetPixel(badge.X + 2, badge.Y + badge.Height / 2).B, Is.GreaterThan(200));
                    Assert.That(result.GetPixel(badge.X - 3, 50).ToArgb(), Is.EqualTo(System.Drawing.Color.Red.ToArgb()));
                }
            }
            finally { System.IO.Directory.Delete(dir, true); }
        }

        [Test]
        public void OpaqueBounds_CropsTheTransparentMargin()
        {
            using (var i = new System.Drawing.Bitmap(20, 10))
            {
                i.SetPixel(3, 2, System.Drawing.Color.Blue);
                i.SetPixel(15, 7, System.Drawing.Color.Blue);
                Assert.That(BannerComposer.OpaqueBounds(i), Is.EqualTo(System.Drawing.Rectangle.FromLTRB(3, 2, 16, 8)));
            }
        }
    }
}

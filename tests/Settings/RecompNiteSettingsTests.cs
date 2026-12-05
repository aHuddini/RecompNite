using System;
using Newtonsoft.Json;
using NUnit.Framework;
using RecompNite.Settings;

namespace RecompNite.Tests.Settings
{
    [TestFixture]
    public class RecompNiteSettingsTests
    {
        [TestCase(CatalogRefresh.OnStart, null)]
        [TestCase(CatalogRefresh.EveryHour, 1)]
        [TestCase(CatalogRefresh.Every3Hours, 3)]
        [TestCase(CatalogRefresh.Every6Hours, 6)]
        [TestCase(CatalogRefresh.Every12Hours, 12)]
        [TestCase((CatalogRefresh)99, null)]
        public void Interval_MapsEachChoice(CatalogRefresh refresh, int? hours)
        {
            Assert.That(RecompNiteSettings.Interval(refresh), Is.EqualTo(hours == null ? (TimeSpan?)null : TimeSpan.FromHours(hours.Value)));
        }

        [Test]
        public void SavedSettingsWithoutTheChoice_RefreshOnlyOnStart()
        {
            var loaded = JsonConvert.DeserializeObject<RecompNiteSettings>("{\"IncludeFullList\":true,\"InstallRoot\":\"D:/Ports\"}");

            Assert.That(loaded.CatalogRefresh, Is.EqualTo(CatalogRefresh.OnStart));
            Assert.That(loaded.IncludeFullList, Is.True);
        }
    }
}

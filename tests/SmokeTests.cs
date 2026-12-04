using NUnit.Framework;
using Playnite.SDK.Plugins;

namespace RecompNite.Tests
{
    public class SmokeTests
    {
        [Test]
        public void Plugin_TypeIsLibraryPlugin()
        {
            Assert.IsTrue(typeof(LibraryPlugin).IsAssignableFrom(typeof(RecompNitePlugin)));
        }
    }
}

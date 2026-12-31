using NUnit.Framework;
using RecompNite.Catalog;

namespace RecompNite.Tests.Catalog
{
    [TestFixture]
    public class RepoAddressTests
    {
        [TestCase(null, "o/r", "https://github.com/o/r", "GitHub", "https://api.github.com/repos/o/r/releases?per_page=30")]
        [TestCase("gitlab", "group/sub/name", "https://gitlab.com/group/sub/name", "GitLab", "https://gitlab.com/api/v4/projects/group%2Fsub%2Fname/releases?per_page=100")]
        [TestCase("forgejo", "git.magicbean.dev/MagicBeanDev/Longshot", "https://git.magicbean.dev/MagicBeanDev/Longshot", "git.magicbean.dev",
            "https://git.magicbean.dev/api/v1/repos/MagicBeanDev/Longshot/releases?limit=50")]
        public void Parse_KnownHosts(string host, string repo, string page, string name, string releases)
        {
            var a = RepoAddress.Parse(RepoAddress.Qualify(host, repo));

            Assert.That((a.PageUrl, a.HostName, a.ReleasesUrl), Is.EqualTo((page, name, releases)));
        }

        // the text is remote: nothing in it may point a request at the player's own network or off the path
        [TestCase("sourceforge", "some/thing")]
        [TestCase("gitlab", "name")]
        [TestCase("gitlab", "group/../name")]
        [TestCase("gitlab", "group/name?x=y")]
        [TestCase("forgejo", "owner/name")]
        [TestCase("forgejo", "localhost/owner/name")]
        [TestCase("forgejo", "nas.local/owner/name")]
        [TestCase("forgejo", "git.home.arpa/owner/name")]
        [TestCase("forgejo", "192.168.1.1/owner/name")]
        [TestCase("forgejo", "127.1/owner/name")]
        [TestCase("forgejo", "git.example.org:8080/owner/name")]
        [TestCase("forgejo", "user@git.example.org/owner/name")]
        [TestCase("forgejo", "git.example.org/owner/..")]
        [TestCase("forgejo", "git.example.org/owner/name/more")]
        [TestCase(null, "")]
        public void Parse_AnythingElse_IsNull(string host, string repo)
        {
            Assert.That(RepoAddress.Parse(RepoAddress.Qualify(host, repo)), Is.Null);
        }
    }
}

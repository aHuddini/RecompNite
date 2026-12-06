using System.Linq;
using Newtonsoft.Json;
using NUnit.Framework;
using RecompNite.Catalog;
using RecompNite.Launch;

namespace RecompNite.Tests.Launch
{
    [TestFixture]
    public class FolderActionsTests
    {
        // shapes as the catalog publishes them (spartanport's folders, dod3's actions), plus the cases that must be dropped
        private const string Json = @"{
            ""folders"": {
                ""saves"": [ { ""path"": ""{install}/user"", ""if"": ""{install}/SpartanPort.exe"" }, { ""path"": ""{local}/spartanport/user"" } ],
                ""logs"": [ { ""path"": ""{install}"" } ],
                ""game"": [ { ""path"": ""{input:game}/x"" } ],
                ""odd"": [ { ""path"": ""{nope}/x"" }, ""text"" ],
                ""net"": [ { ""path"": ""{install}"", ""if"": ""//evil/share/x"" }, { ""path"": ""//evil/share"" }, { ""path"": ""C:/Windows"" },
                           { ""path"": ""{install}/../.."" } ]
            },
            ""actions"": [
                { ""id"": ""saves"", ""label"": ""Open Saves Folder"", ""open"": ""saves"" },
                { ""id"": ""logs"", ""label"": "" Open Log Folder "", ""open"": ""logs"" },
                { ""id"": ""dup"", ""label"": ""Open Log Folder"", ""open"": ""saves"" },
                { ""id"": ""cache"", ""label"": ""Clear Cache"", ""clear"": ""cache"" },
                { ""id"": ""game"", ""label"": ""Open Game Folder"", ""open"": ""game"" },
                { ""id"": ""odd"", ""label"": ""Odd"", ""open"": ""odd"" },
                { ""id"": ""none"", ""label"": ""Missing"", ""open"": ""mods"" },
                { ""id"": ""net"", ""label"": ""Network"", ""open"": ""net"" },
                ""text"", { ""label"": 3, ""open"": ""logs"" }
            ] }";

        private static readonly PlaceholderContext Ctx = new PlaceholderContext { Install = @"C:\G\sp", Local = @"C:\U\Local", Game = "" };

        [Test]
        public void For_OpenButtons_ResolveFirstCandidateThatApplies()
        {
            var manifest = JsonConvert.DeserializeObject<RlManifest>(Json);

            var absent = FolderActions.For(manifest, Ctx, _ => false);
            Assert.That(absent.Select(a => a.Label + "=" + a.Folder),
                Is.EqualTo(new[] { @"Open Saves Folder=C:\U\Local\spartanport\user", @"Open Log Folder=C:\G\sp" }));

            var present = FolderActions.For(manifest, Ctx, p => p == @"C:\G\sp\SpartanPort.exe");
            Assert.AreEqual(@"C:\G\sp\user", present[0].Folder);
        }

        // even checking a network path makes Windows connect to it with the user's credentials
        [Test]
        public void For_PathsOffTheKnownBases_AreNeverCheckedOrOffered()
        {
            var checkedPaths = new System.Collections.Generic.List<string>();
            var actions = FolderActions.For(JsonConvert.DeserializeObject<RlManifest>(Json), Ctx, p => { checkedPaths.Add(p); return true; });
            Assert.That(actions.Select(a => a.Label), Has.No.Member("Network"));
            Assert.That(checkedPaths, Has.None.StartsWith(@"\\"));
        }

        [Test]
        public void For_NoActionsOrFolders_IsEmpty()
        {
            Assert.IsEmpty(FolderActions.For(null, Ctx, _ => true));
            Assert.IsEmpty(FolderActions.For(JsonConvert.DeserializeObject<RlManifest>(@"{ ""actions"": {}, ""folders"": [] }"), Ctx, _ => true));
        }
    }
}

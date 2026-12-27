using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RecompNite.Catalog;
using RecompNite.Library;

namespace RecompNite.Curated
{
    // a port the owner listed from a suggestion: on GitHub, and not in RecompLauncher's catalog
    public class CommunityPort
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("game")] public string Game { get; set; }
        [JsonProperty("origin")] public string Origin { get; set; }
        // GitHub "owner/name"
        [JsonProperty("repo")] public string Repo { get; set; }
        // the Windows download's name, * for the parts that change
        [JsonProperty("asset")] public string Asset { get; set; }
        // the program to start, inside the install folder
        [JsonProperty("start")] public string Start { get; set; }
        [JsonProperty("author")] public string Author { get; set; }
        [JsonProperty("license")] public string License { get; set; }
        [JsonProperty("blurb")] public string Blurb { get; set; }
        [JsonProperty("needs")] public string Needs { get; set; }
        [JsonProperty("ai")] public RlAi Ai { get; set; }
        [JsonProperty("about")] public RlAbout About { get; set; }
        [JsonProperty("added")] public string Added { get; set; }
        [JsonProperty("cover")] public string Cover { get; set; }
        [JsonProperty("hero")] public string Hero { get; set; }
        [JsonProperty("quiver")] public string Quiver { get; set; }
    }

    public static class CommunityPorts
    {
        // Adds the list's ports to the catalog, where the rest of the add-on treats them as any other port. One whose
        // repository the catalog can install already is left out, and its id becomes a rename, so an install made from
        // here follows the port. Returns how many entries could not be used; never throws, whatever the list holds.
        public static int Merge(RlCatalog catalog, JToken list)
        {
            if (list == null || list.Type == JTokenType.Null) return 0;
            if (!(list is JArray items)) return 1;

            var ids = new HashSet<string>(catalog.Apps.Select(a => a.Id).Where(id => id != null), StringComparer.OrdinalIgnoreCase);
            // listed without a Windows download, a port is not in the Recomps view, so the community entry stays
            var listed = catalog.Apps.Where(Installability.IsInstallable).GroupBy(a => RecompHaven.RepoKey(a.Repo) ?? "").ToDictionary(g => g.Key, g => g.First().Id);
            var skipped = 0;
            foreach (var item in items)
            {
                var port = Read(item);
                if (port == null || !ids.Add(port.Id)) skipped++;
                else if (listed.TryGetValue(RecompHaven.RepoKey(port.Repo), out var id)) catalog.Replaced[port.Id] = id;
                else catalog.Apps.Add(App(port, catalog));
            }
            return skipped;
        }

        // null when a needed part is missing or not what it should be
        private static CommunityPort Read(JToken item)
        {
            CommunityPort p;
            try { p = item.ToObject<CommunityPort>(); }
            catch (Exception ex) when (ex is JsonException || ex is FormatException || ex is ArgumentException) { return null; }
            return p == null || new[] { p.Id, p.Name, p.Game, p.Origin, p.Asset }.Any(string.IsNullOrWhiteSpace) || SafeUrl.GitHubRepo(p.Repo) == null
                || GameNameKey.Normalize(p.Game).Length == 0 ? null : p;
        }

        private static RlApp App(CommunityPort p, RlCatalog catalog) => new RlApp
        {
            Community = true, QuiverUrl = SafeUrl.Https(p.Quiver, "quiverlauncher.com"),
            Id = p.Id, Name = p.Name, Game = p.Game, Origin = p.Origin, Repo = p.Repo.Trim(),
            // the same game under a title of the catalog's: joined to it, or the game would show twice
            Title = catalog.Titles.FirstOrDefault(t => t.Origin == p.Origin && GameNameKey.Normalize(t.Name) == GameNameKey.Normalize(p.Game))?.Id,
            Systems = new List<string> { "windows" },
            Assets = new Dictionary<string, string> { ["windows"] = p.Asset },
            Boot = new RlBoot { Start = p.Start },
            Author = p.Author, License = p.License, Blurb = p.Blurb, Needs = p.Needs, Ai = p.Ai, About = p.About, Added = p.Added,
            Cover = SafeUrl.Https(p.Cover), Hero = SafeUrl.Https(p.Hero)
        };
    }
}

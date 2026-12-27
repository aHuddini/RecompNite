using System;
using System.Collections.Generic;
using System.Linq;
using RecompNite.Catalog;
using RecompNite.Curated;

namespace RecompNite.Library
{
    public static class LibraryBuilder
    {
        private const string PickPrefix = "pc:";

        private class Draft
        {
            public string Id, Name, Origin;
            public RlTitle Title;
            public RlSubGame SubGame;
            public List<RlApp> Apps = new List<RlApp>();
        }

        public static IReadOnlyList<LibraryEntry> Build(RlCatalog catalog, CuratedList curated, bool includeFullList)
        {
            var apps = new Dictionary<string, RlApp>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in catalog.Apps.Where(a => a?.Id != null))
                if (!apps.ContainsKey(a.Id)) apps[a.Id] = a;

            RlApp Resolve(string id)
            {
                for (var hop = 0; id != null && hop <= Common.Constants.MaxReplacedHops; hop++)
                {
                    if (apps.TryGetValue(id, out var app)) return app;
                    if (!catalog.Replaced.TryGetValue(id, out id)) return null;
                }
                return null;
            }

            var drafts = DraftTitles(catalog, Resolve);
            var knownTitles = new HashSet<string>(drafts.Keys);
            foreach (var d in DraftGroups(catalog, knownTitles)) drafts[d.Id] = d;

            var entries = new List<LibraryEntry>();
            var seen = new HashSet<string>();
            foreach (var c in curated?.Titles ?? new List<CuratedEntry>())
            {
                var draft = FindDraft(c, drafts, Resolve, knownTitles);
                if (draft == null || !seen.Add(draft.Id)) continue;
                var entry = Make(draft, c, Resolve);
                if (entry != null) entries.Add(entry);
            }

            if (!includeFullList) return entries;

            var rest = new List<LibraryEntry>();
            foreach (var d in drafts.Values.Where(d => !seen.Contains(d.Id)))
            {
                var entry = Make(d, null, Resolve);
                if (entry != null) rest.Add(entry);
            }
            entries.AddRange(rest.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.GameId, StringComparer.Ordinal));
            return entries;
        }

        // the games the settings put in the player's library: every one RecompLauncher lists, or none; a game only the
        // community list has is the player's to add
        public static IReadOnlyList<LibraryEntry> ForLibrary(IReadOnlyList<LibraryEntry> full, bool includeFullList) =>
            includeFullList ? full.Where(e => !e.CommunityOnly).ToList() : new List<LibraryEntry>();

        private static Dictionary<string, Draft> DraftTitles(RlCatalog catalog, Func<string, RlApp> resolve)
        {
            var drafts = new Dictionary<string, Draft>();
            // an app can name its title without the title's pc list naming it back
            var linked = catalog.Apps.Where(a => a?.Id != null && a.Title != null).ToLookup(a => a.Title);
            foreach (var t in catalog.Titles.Where(t => t?.Id != null))
            {
                // the pc list can name apps the catalog does not have
                drafts[t.Id] = new Draft
                {
                    Id = t.Id, Name = t.Name, Origin = t.Origin, Title = t,
                    Apps = t.Pc.Select(resolve).Where(a => a != null).Concat(linked[t.Id]).ToList()
                };
            }
            return drafts;
        }

        private static IEnumerable<Draft> DraftGroups(RlCatalog catalog, HashSet<string> knownTitles)
        {
            var groups = new Dictionary<string, List<(RlApp App, RlSubGame Sub)>>();
            foreach (var a in catalog.Apps.Where(a => a?.Id != null && (a.Title == null || !knownTitles.Contains(a.Title))))
            {
                var members = a.Games != null && a.Games.Count > 0
                    ? a.Games.Where(g => !string.IsNullOrWhiteSpace(g?.Name)).Select(g => (a, g))
                    : new[] { (a, (RlSubGame)null) };
                foreach (var m in members)
                {
                    var key = GameNameKey.Normalize(m.Item2?.Name ?? a.Game);
                    if (key.Length == 0) continue;
                    var id = GroupId(a.Origin, key);
                    if (!groups.TryGetValue(id, out var list)) groups[id] = list = new List<(RlApp, RlSubGame)>();
                    list.Add((a, m.Item2));
                }
            }

            foreach (var g in groups)
            {
                var lead = g.Value.OrderByDescending(m => m.App.Stars).First();
                yield return new Draft
                {
                    Id = g.Key, Origin = lead.App.Origin, SubGame = lead.Sub,
                    Name = lead.Sub?.Name ?? lead.App.Game ?? lead.App.Name,
                    Apps = g.Value.Select(m => m.App).ToList()
                };
            }
        }

        private static string GroupId(string origin, string key)
        {
            return "g:" + origin + ":" + key;
        }

        private static Draft FindDraft(CuratedEntry c, Dictionary<string, Draft> drafts, Func<string, RlApp> resolve, HashSet<string> knownTitles)
        {
            Draft d;
            if (!string.IsNullOrEmpty(c.Title))
                return drafts.TryGetValue(c.Title, out d) && d.Title != null ? d : null;

            var app = resolve(c.App);
            if (app == null) return null;
            if (app.Title != null && knownTitles.Contains(app.Title)) return drafts[app.Title];

            var id = GroupId(app.Origin, GameNameKey.Normalize(app.Game));
            if (drafts.TryGetValue(id, out d)) return d;

            // a multi-game port has no group under its combined name; curate it as one entry
            d = new Draft { Id = id, Name = app.Game ?? app.Name, Origin = app.Origin, Apps = { app } };
            drafts[id] = d;
            return d;
        }

        private static LibraryEntry Make(Draft d, CuratedEntry c, Func<string, RlApp> resolve)
        {
            var candidates = d.Apps.Concat((c?.AddProjects ?? new List<string>()).Select(resolve).Where(a => a != null));
            var projects = candidates.Where(Installability.IsInstallable).GroupBy(a => a.Id).Select(g => g.First()).ToList();
            if (projects.Count == 0) return null;

            return new LibraryEntry
            {
                GameId = d.Id, Name = d.Name, Origin = d.Origin, IsCurated = c != null, Curated = c,
                Title = d.Title, SubGame = d.SubGame, Projects = projects,
                DefaultProjectId = PickDefault(projects, c?.Pick, d.Title?.Pick, resolve)
            };
        }

        private static string PickDefault(List<RlApp> projects, string curatedPick, string titlePick, Func<string, RlApp> resolve)
        {
            var picked = Among(projects, curatedPick, resolve);
            if (picked != null) return picked.Id;

            // a catalog pick that is blocked is not worth defaulting to
            picked = Among(projects, titlePick != null && titlePick.StartsWith(PickPrefix) ? titlePick.Substring(PickPrefix.Length) : titlePick, resolve);
            if (picked != null && ScanPolicy.Evaluate(picked) != ScanVerdict.Block) return picked.Id;

            // a community port only when the game has no other
            var byStars = projects.Where(a => !a.Community).DefaultIfEmpty(projects[0]).OrderByDescending(a => a.Stars).ToList();
            return (byStars.FirstOrDefault(a => ScanPolicy.Evaluate(a) != ScanVerdict.Block) ?? byStars[0]).Id;
        }

        private static RlApp Among(List<RlApp> projects, string id, Func<string, RlApp> resolve)
        {
            var app = id == null ? null : resolve(id);
            return app == null ? null : projects.FirstOrDefault(p => p.Id == app.Id);
        }
    }
}

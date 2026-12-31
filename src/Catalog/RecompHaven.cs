using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RecompNite.Common;

namespace RecompNite.Catalog
{
    // one project as recomphaven.com lists it: only what RecompNite shows beside RecompLauncher's data
    public class HavenProject
    {
        [JsonProperty("id")] public string Id { get; set; }
        // the game's name; its RecompHaven page is named after it
        [JsonProperty("title")] public string Title { get; set; }
        [JsonProperty("repo")] public string Repo { get; set; }
        // released | beta | development | abandoned
        [JsonProperty("stage")] public string Stage { get; set; }
        // S to D, RecompHaven's own grade
        [JsonProperty("quality")] public string Quality { get; set; }
        // true when the project discloses substantial AI-generated code; false says nothing either way
        [JsonProperty("ai")] public bool Ai { get; set; }
        // set while the site hides the project for holding what look like game images
        [JsonProperty("romFiles")] public JToken RomFiles { get; set; }

        [JsonIgnore] public string Grade => RecompHaven.GradeName(Quality);
        [JsonIgnore]
        public string PageUrl
        {
            get
            {
                var slug = RecompHaven.Slug(Title);
                return slug.Length == 0 ? Constants.RecompHavenSite : Constants.RecompHavenSite + "/games/" + slug + "/";
            }
        }
    }

    public static class RecompHaven
    {
        private const string ListMarker = "window.RECOMPS";

        // data/recomps.js: a script that sets window.RECOMPS to a JSON array. Projects the site hides are left out; a
        // file with none readable throws, so a broken export never replaces a good copy.
        public static List<HavenProject> Parse(string script)
        {
            var at = script?.IndexOf(ListMarker, StringComparison.Ordinal) ?? -1;
            var start = at < 0 ? -1 : script.IndexOf('[', at);
            if (start < 0) throw new CatalogFormatException("RecompHaven's list is not in the file.");

            JArray items;
            try
            {
                using (var reader = new JsonTextReader(new StringReader(script.Substring(start))))
                    items = JArray.Load(reader);
            }
            catch (JsonException ex)
            {
                throw new CatalogFormatException("RecompHaven's list is not valid JSON.", ex);
            }

            var list = new List<HavenProject>();
            foreach (var item in items)
            {
                try
                {
                    var p = item.ToObject<HavenProject>();
                    if (p != null && !string.IsNullOrWhiteSpace(p.Id) && p.RomFiles == null) list.Add(p);
                }
                catch (Exception ex) when (ex is JsonException || ex is FormatException)
                {
                }
            }
            if (list.Count == 0) throw new CatalogFormatException("RecompHaven's list is empty.");
            return list;
        }

        // gives each catalog app RecompHaven's entry for the same GitHub repository
        public static void Attach(RlCatalog catalog, IReadOnlyList<HavenProject> projects)
        {
            var byRepo = new Dictionary<string, HavenProject>();
            foreach (var p in projects)
            {
                var key = RepoKey(p.Repo);
                if (key != null && !byRepo.ContainsKey(key)) byRepo[key] = p;
            }
            foreach (var app in catalog.Apps)
            {
                var key = RepoKey(app.Repo);
                app.Haven = key != null && byRepo.TryGetValue(key, out var p) ? p : null;
            }
        }

        // "owner/name" in lower case from a GitHub link or the catalog's "owner/name"; null for anything else
        public static string RepoKey(string repo)
        {
            var r = repo?.Trim();
            if (string.IsNullOrEmpty(r)) return null;
            // a host other than github.com fails: its ':' fits neither name
            var m = Regex.Match(r, @"^(?:https?://(?:www\.)?github\.com/)?([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+?)(?:\.git)?/?$", RegexOptions.IgnoreCase);
            return m.Success ? (m.Groups[1].Value + "/" + m.Groups[2].Value).ToLowerInvariant() : null;
        }

        public static string GradeName(string quality)
        {
            switch ((quality ?? "").Trim().ToUpperInvariant())
            {
                case "S": return "Definitive";
                case "A": return "Complete";
                case "B": return "Playable";
                case "C": return "Rough";
                case "D": return "Experimental";
                default: return null;
            }
        }

        // the site's own slugOf: a trailing bracketed note goes unless it is a year, accents fold, ' and . drop
        internal static string Slug(string title)
        {
            var s = Regex.Replace(title ?? "", @"\s*\((?!\d{4}\))[^)]*\)\s*$", "");
            var folded = new StringBuilder();
            foreach (var c in s.Normalize(NormalizationForm.FormKD))
                if (c < 128) folded.Append(c);
            s = Regex.Replace(folded.ToString().ToLowerInvariant(), "['.]", "");
            return Regex.Replace(s, "[^a-z0-9]+", "-").Trim('-');
        }
    }
}

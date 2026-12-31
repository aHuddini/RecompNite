using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RecompNite.Library;

namespace RecompNite.Catalog
{
    public class CatalogFormatException : Exception
    {
        public CatalogFormatException(string message, Exception inner = null) : base(message, inner) { }
    }

    public static class CatalogParser
    {
        private const int SupportedVersion = 1;
        // a group for this launcher version or later is held back from every launcher there is
        private const int NeverReleasedMajor = 99;

        public static RlCatalog Parse(string json)
        {
            JObject root;
            try
            {
                root = JObject.Parse(json);
            }
            catch (Exception ex) when (ex is JsonException || ex is ArgumentNullException)
            {
                throw new CatalogFormatException("The catalog is not valid JSON.", ex);
            }

            if (!int.TryParse(root["catalogVersion"]?.ToString(), out var version) || version != SupportedVersion)
                throw new CatalogFormatException("Unsupported catalog version: " + root["catalogVersion"]);
            if (!(root["apps"] is JArray))
                throw new CatalogFormatException("The catalog has no apps list.");

            // one bad entry must not take the other ~2300 apps down with it
            var serializer = JsonSerializer.Create(new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore });
            var catalog = new RlCatalog { CatalogVersion = SupportedVersion };
            catalog.Apps = ReadEntries<RlApp>(root["apps"], serializer, catalog);
            AddNewerApps(root["apps_min"] as JArray, serializer, catalog);
            foreach (var app in catalog.Apps) app.Repo = RepoAddress.Qualify(app.Host, app.Repo);
            catalog.Titles = ReadEntries<RlTitle>(root["titles"], serializer, catalog);
            catalog.Origins = ReadEntries<RlOrigin>(root["origins"], serializer, catalog);
            catalog.Labels = PlatformLabel.Read(root["labels"]);
            if (root["replaced"] is JObject replaced)
                foreach (var p in replaced.Properties())
                    if (p.Value is JValue v && v.Value != null) catalog.Replaced[p.Name] = v.ToString();
            return catalog;
        }

        // Ports only newer RecompLauncher versions can handle sit in a list of their own: [{"min": version, "apps": [...]}].
        // Those RecompNite can install join the rest; an id the main list has keeps the main list's entry.
        private static void AddNewerApps(JArray groups, JsonSerializer serializer, RlCatalog catalog)
        {
            if (groups == null) return;
            var known = new HashSet<string>(catalog.Apps.Select(a => a.Id ?? ""), StringComparer.Ordinal);
            foreach (var group in groups.OfType<JObject>())
            {
                if (int.TryParse(group["min"]?.ToString().Split('.')[0], out var major) && major >= NeverReleasedMajor) continue;
                foreach (var app in ReadEntries<RlApp>(group["apps"], serializer, catalog))
                    if (!string.IsNullOrEmpty(app.Id) && Installability.IsInstallable(app)
                        && RepoAddress.Parse(RepoAddress.Qualify(app.Host, app.Repo)) != null && known.Add(app.Id)) catalog.Apps.Add(app);
            }
        }

        private static List<T> ReadEntries<T>(JToken array, JsonSerializer serializer, RlCatalog catalog)
        {
            var list = new List<T>();
            if (!(array is JArray items)) return list;
            foreach (var item in items)
            {
                try
                {
                    var entry = item.ToObject<T>(serializer);
                    if (entry != null) list.Add(entry);
                }
                catch (Exception ex) when (ex is JsonException || ex is FormatException)
                {
                    catalog.SkippedEntries++;
                }
            }
            return list;
        }
    }
}

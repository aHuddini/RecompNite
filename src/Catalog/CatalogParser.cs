using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RecompNite.Catalog
{
    public class CatalogFormatException : Exception
    {
        public CatalogFormatException(string message, Exception inner = null) : base(message, inner) { }
    }

    public static class CatalogParser
    {
        private const int SupportedVersion = 1;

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
            // apps gated to newer launchers ship apart, as groups of { min, apps }; take the ones "apps" lacks
            var ids = new HashSet<string>(catalog.Apps.Select(a => a.Id).Where(id => id != null));
            if (root["apps_min"] is JArray groups)
                foreach (var group in groups.OfType<JObject>())
                    foreach (var app in ReadEntries<RlApp>(group["apps"], serializer, catalog))
                        if (app.Id != null && ids.Add(app.Id)) catalog.Apps.Add(app);
            catalog.Titles = ReadEntries<RlTitle>(root["titles"], serializer, catalog);
            catalog.Origins = ReadEntries<RlOrigin>(root["origins"], serializer, catalog);
            catalog.Labels = PlatformLabel.Read(root["labels"]);
            if (root["replaced"] is JObject replaced)
                foreach (var p in replaced.Properties())
                    if (p.Value is JValue v && v.Value != null) catalog.Replaced[p.Name] = v.ToString();
            return catalog;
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

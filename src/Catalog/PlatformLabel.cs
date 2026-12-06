using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using RecompNite.Library;

namespace RecompNite.Catalog
{
    // A platform's case-top banner strip (its logo on the platform's band), from the catalog's labels map. Remote and
    // untrusted: only https pictures on recompstore.com, with a sane width/height.
    public class PlatformLabel
    {
        // Tuning: the strips are about 5.8:1; past this it is not a strip a pill row can hold
        private const double MaxAspect = 20;

        public string Url { get; set; }
        // width / height
        public double Aspect { get; set; }

        // origin -> label; an entry that is not a usable strip is left out
        public static Dictionary<string, PlatformLabel> Read(JToken labels)
        {
            var found = new Dictionary<string, PlatformLabel>(StringComparer.OrdinalIgnoreCase);
            if (!(labels is JObject map)) return found;
            foreach (var p in map.Properties())
            {
                if (!(p.Value is JObject label)) continue;
                var url = SafeUrl.Https((label["src"] as JValue)?.Value as string, "recompstore.com");
                var a = label["a"];
                var aspect = a != null && (a.Type == JTokenType.Float || a.Type == JTokenType.Integer) ? (double)a : double.NaN;
                if (url == null || !(aspect > 0 && aspect <= MaxAspect)) continue;
                found[p.Name] = new PlatformLabel { Url = url, Aspect = aspect };
            }
            return found;
        }
    }
}

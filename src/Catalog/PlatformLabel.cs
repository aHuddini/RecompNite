using System;
using System.Collections.Generic;
using System.IO;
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
        // RecompNite's own strips are drawn 600 x 104, the catalog's shape
        private const double OwnAspect = 600.0 / 104;

        public string Url { get; set; }
        // one of RecompNite's own strips, on disk beside the add-on; null for the catalog's
        public string File { get; set; }
        // width / height
        public double Aspect { get; set; }
        // true: the strip takes the cover's top band and the art starts below it; false: it lies over the art
        public bool Push { get; set; }
        // how far down the cover the strip starts, as a fraction of its height; 0 when not given or not a fraction
        public double Top { get; set; }

        // origin -> label; an entry that is not a usable strip is left out
        public static Dictionary<string, PlatformLabel> Read(JToken labels)
        {
            var found = new Dictionary<string, PlatformLabel>(StringComparer.OrdinalIgnoreCase);
            if (!(labels is JObject map)) return found;
            foreach (var p in map.Properties())
            {
                if (!(p.Value is JObject label)) continue;
                var url = SafeUrl.Https((label["src"] as JValue)?.Value as string, "recompstore.com");
                var aspect = Number(label["a"]);
                if (url == null || !(aspect > 0 && aspect <= MaxAspect)) continue;
                var top = Number(label["y"]);
                found[p.Name] = new PlatformLabel
                {
                    Url = url, Aspect = aspect,
                    Push = label["push"]?.Type == JTokenType.Boolean && (bool)label["push"],
                    Top = top >= 0 && top < 1 ? top : 0
                };
            }
            return found;
        }

        // the catalog's labels plus RecompNite's own strips (<origin>.png in dir) for the platforms it has none for; the
        // catalog's always win
        public static Dictionary<string, PlatformLabel> WithOwn(IReadOnlyDictionary<string, PlatformLabel> labels, string dir)
        {
            var all = new Dictionary<string, PlatformLabel>(StringComparer.OrdinalIgnoreCase);
            if (labels != null) foreach (var l in labels) all[l.Key] = l.Value;
            if (dir == null || !Directory.Exists(dir)) return all;
            foreach (var path in Directory.GetFiles(dir, "*.png"))
            {
                var origin = Path.GetFileNameWithoutExtension(path);
                if (!all.ContainsKey(origin)) all[origin] = new PlatformLabel { Url = path, File = path, Aspect = OwnAspect, Push = true };
            }
            return all;
        }

        private static double Number(JToken t) =>
            t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) ? (double)t : double.NaN;
    }
}

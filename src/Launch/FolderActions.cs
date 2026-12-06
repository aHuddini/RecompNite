using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using RecompNite.Catalog;
using RecompNite.Install;

namespace RecompNite.Launch
{
    public class FolderAction
    {
        public string Label { get; set; }
        public string Folder { get; set; }
    }

    // The manifest's "open a folder" buttons: each names a folder, given as candidate paths tried in order, a candidate with
    // "if" applying only when that path exists. "clear" buttons delete files, so they are left out. Paths come from the remote
    // catalog, so only a full local path with every placeholder filled is kept.
    public static class FolderActions
    {
        public static IReadOnlyList<FolderAction> For(RlManifest manifest, PlaceholderContext ctx, Func<string, bool> exists)
        {
            var list = new List<FolderAction>();
            if (!(manifest?.Actions is JArray actions) || !(manifest.Folders is JObject folders)) return list;
            foreach (var action in actions.OfType<JObject>())
            {
                var label = Text(action["label"])?.Trim();
                var open = Text(action["open"]);
                if (string.IsNullOrEmpty(label) || open == null || list.Any(a => a.Label == label)) continue;
                var folder = Pick(folders[open] as JArray, ctx, exists);
                if (folder != null) list.Add(new FolderAction { Label = label, Folder = folder });
            }
            return list;
        }

        private static string Pick(JArray candidates, PlaceholderContext ctx, Func<string, bool> exists)
        {
            if (candidates == null) return null;
            foreach (var candidate in candidates.OfType<JObject>())
            {
                var condition = candidate["if"];
                if (condition != null)
                {
                    var test = Resolve(Text(condition), ctx);
                    if (test == null || !exists(test)) continue;
                }
                var path = Resolve(Text(candidate["path"]), ctx);
                if (path != null) return path;
            }
            return null;
        }

        // a local drive path with every placeholder filled, at or under one of the known bases (install folder, AppData, home…);
        // null otherwise. Never a network path: even checking one makes Windows connect to that host with the user's credentials.
        private static string Resolve(string template, PlaceholderContext ctx)
        {
            if (string.IsNullOrWhiteSpace(template)) return null;
            var path = Placeholders.Resolve(template, ctx);
            var local = path.Length > 2 && char.IsLetter(path[0]) && path[1] == ':' && path[2] == '\\';
            if (path.Contains("{") || !local) return null;
            string full;
            try { full = Path.GetFullPath(path).TrimEnd('\\'); }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return null;
            }
            var bases = new[] { ctx.Install, ctx.Data, ctx.Documents, ctx.Local, ctx.Config, ctx.AppData, ctx.Home };
            return bases.Any(b => !string.IsNullOrEmpty(b) && (string.Equals(full, b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                || InstallPaths.RelativeInside(b, full) != null)) ? full : null;
        }

        private static string Text(JToken token) => token?.Type == JTokenType.String ? (string)token : null;
    }
}

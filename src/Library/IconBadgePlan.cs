using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RecompNite.Library
{
    // what RecompNite remembers about one badged icon
    public class BadgeRecord
    {
        // the image link the badge was drawn on; "" for the plain tile
        [JsonProperty("source")] public string Source { get; set; }
        // the drawing it wears; maps written before styles were recorded hold version 1
        [JsonProperty("style")] public int Style { get; set; } = 1;
        // the Playnite database file RecompNite wrote; null for version 1, which did not record it
        [JsonProperty("file")] public string File { get; set; }
    }

    // Which RecompNite games need the "R" block on their icon. Each game is badged once, so an icon the player changes
    // afterwards stays theirs; a game still wearing an older badge RecompNite drew gets the current one.
    public static class IconBadgePlan
    {
        // games: Playnite id, the catalog's icon and cover links, and the game's icon now. isOldBadge answers, for a
        // version 1 record with no file, whether the icon now is still that badge. Sources: images to try in order, a
        // first badge starting with Playnite's own icon file (no download); empty means a plain tile.
        public static IReadOnlyList<(Guid Id, IReadOnlyList<string> Sources)> Plan(
            IEnumerable<(Guid Id, string Icon, string Cover, string CurrentIcon)> games, IReadOnlyDictionary<Guid, BadgeRecord> badged,
            int style, Func<string, bool> isOldBadge)
        {
            return games
                .Where(g => !badged.TryGetValue(g.Id, out var record) || Redo(record, g.CurrentIcon, style, isOldBadge))
                // a redo starts from the catalog: the icon now is the old badge
                .Select(g => (g.Id, (IReadOnlyList<string>)new[]
                    {
                        badged.ContainsKey(g.Id) || !IsDatabaseFile(g.CurrentIcon) ? null : g.CurrentIcon,
                        SafeUrl.Https(g.Icon), SafeUrl.Https(g.Cover)
                    }.Where(u => u != null).Distinct().ToList()))
                .ToList();
        }

        // Playnite keeps its own files as "<game id>\<file>"; a link or a full path is not one of them
        public static bool IsDatabaseFile(string path) =>
            !string.IsNullOrEmpty(path) && !path.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !System.IO.Path.IsPathRooted(path);

        private static bool Redo(BadgeRecord record, string currentIcon, int style, Func<string, bool> isOldBadge)
        {
            if (record.Style >= style || string.IsNullOrEmpty(currentIcon)) return false;
            return record.File != null ? record.File == currentIcon : isOldBadge(currentIcon);
        }

        // reads badges.json, including the first version's map of game id to source link
        public static Dictionary<Guid, BadgeRecord> ParseMap(string json)
        {
            var map = new Dictionary<Guid, BadgeRecord>();
            var root = JObject.Parse(json);
            foreach (var p in root.Properties())
            {
                if (!Guid.TryParse(p.Name, out var id)) continue;
                map[id] = p.Value.Type == JTokenType.Object ? p.Value.ToObject<BadgeRecord>()
                    : new BadgeRecord { Source = p.Value.Type == JTokenType.String ? (string)p.Value : "" };
            }
            return map;
        }
    }
}

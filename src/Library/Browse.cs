using System;
using System.Collections.Generic;
using System.Linq;

namespace RecompNite.Library
{
    public enum BrowseShow { All, Curated, InLibrary, Installed }

    public enum BrowseAction { Install, AddToLibrary, Play, Update, ShowInLibrary }

    // the Recomps view's decisions: order, search and filters, rows of tiles, arrow-key moves and what a game offers
    public static class Browse
    {
        // curated games in the curated list's order, then the rest by their recommended project's stars, most first
        public static IReadOnlyList<LibraryEntry> Order(IEnumerable<LibraryEntry> entries)
        {
            var list = entries.ToList();
            return list.Where(e => e.IsCurated)
                .Concat(list.Where(e => !e.IsCurated).OrderByDescending(Stars).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
                .ToList();
        }

        private static int Stars(LibraryEntry e) => (e.Projects.FirstOrDefault(p => p.Id == e.DefaultProjectId) ?? e.Projects[0]).Stars;

        // search matches the game's name or any of its projects', ignoring case, spaces and punctuation; origin null: any
        public static bool Matches(LibraryEntry e, bool inLibrary, bool installed, string search, BrowseShow show, string origin)
        {
            if (show == BrowseShow.Curated && !e.IsCurated) return false;
            if (show == BrowseShow.InLibrary && !inLibrary) return false;
            if (show == BrowseShow.Installed && !installed) return false;
            if (origin != null && !string.Equals(e.Origin, origin, StringComparison.OrdinalIgnoreCase)) return false;
            var key = GameNameKey.Normalize(search);
            return key.Length == 0 || GameNameKey.Normalize(e.Name).Contains(key) || e.Projects.Any(p => GameNameKey.Normalize(p.Name).Contains(key));
        }

        public static int PerRow(double width, double tileWidth) => Math.Max(1, (int)(width / tileWidth));

        public static IReadOnlyList<IReadOnlyList<T>> Rows<T>(IReadOnlyList<T> items, int perRow)
        {
            var rows = new List<IReadOnlyList<T>>();
            for (var i = 0; i < items.Count; i += perRow) rows.Add(items.Skip(i).Take(perRow).ToList());
            return rows;
        }

        // the tile an arrow key leads to: left and right run on across rows; down from above a short last row lands on
        // its last tile; at an edge it stays. -1 is "none yet", which any key turns into the first tile.
        public static int Move(int index, int dx, int dy, int count, int perRow)
        {
            if (count == 0) return -1;
            if (index < 0) return 0;
            var next = index + dx + dy * perRow;
            if (next < 0) return index;
            if (next >= count) return dy > 0 && (count - 1) / perRow > index / perRow ? count - 1 : index;
            return next;
        }

        // the first one is the main action
        public static IReadOnlyList<BrowseAction> Actions(bool inLibrary, bool installed, bool updateKnown)
        {
            if (installed)
                return updateKnown
                    ? new[] { BrowseAction.Play, BrowseAction.Update, BrowseAction.ShowInLibrary }
                    : new[] { BrowseAction.Play, BrowseAction.ShowInLibrary };
            return inLibrary
                ? new[] { BrowseAction.Install, BrowseAction.ShowInLibrary }
                : new[] { BrowseAction.Install, BrowseAction.AddToLibrary };
        }

        // the origins the entries come from, as (origin, name) by name; an origin the catalog does not name shows its id
        public static IReadOnlyList<KeyValuePair<string, string>> Platforms(IEnumerable<LibraryEntry> entries, IReadOnlyDictionary<string, string> names)
        {
            return entries.Select(e => e.Origin).Where(o => !string.IsNullOrEmpty(o)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(o => new KeyValuePair<string, string>(o, names != null && names.TryGetValue(o, out var n) && !string.IsNullOrWhiteSpace(n) ? n : o))
                .OrderBy(p => p.Value, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }
}

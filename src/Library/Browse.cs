using System;
using System.Collections.Generic;
using System.Linq;
using RecompNite.Common;

namespace RecompNite.Library
{
    public enum BrowseShow { All, Curated, InLibrary, Installed }

    public enum BrowseAction { Install, AddToLibrary, Play, Update, ShowInLibrary }

    // a row of the grid: a section heading (Items empty) or a row of tiles (Header null); Key names the section it is in
    public class BrowseRow<T>
    {
        public string Key { get; }
        public string Header { get; }
        public bool Collapsed { get; }
        public IReadOnlyList<T> Items { get; }

        public BrowseRow(string key, string header, bool collapsed, IReadOnlyList<T> items)
        {
            Key = key;
            Header = header;
            Collapsed = collapsed;
            Items = items;
        }
    }

    // one section of the grid before it is cut into rows
    public class BrowseSection<T>
    {
        public string Key { get; set; }
        public string Header { get; set; }
        public IReadOnlyList<T> Items { get; set; }
    }

    // the Recomps view's decisions: order, search and filters, rows of tiles, arrow-key moves and what a game offers
    public static class Browse
    {
        public const string CuratedKey = "curated";
        public const string AllGamesKey = "all";

        // curated games in the curated list's order, then the rest by name
        public static IReadOnlyList<LibraryEntry> Order(IEnumerable<LibraryEntry> entries)
        {
            var list = entries.ToList();
            return list.Where(e => e.IsCurated).Concat(ByName(list.Where(e => !e.IsCurated), e => e.Name)).ToList();
        }

        // alphabetical as people read it: case and accents as the culture sorts them, a leading "The " left out
        public static IEnumerable<T> ByName<T>(IEnumerable<T> items, Func<T, string> name) =>
            items.OrderBy(i => SortKey(name(i)), StringComparer.CurrentCultureIgnoreCase);

        public static string SortKey(string name)
        {
            var trimmed = (name ?? "").Trim();
            return trimmed.StartsWith("The ", StringComparison.OrdinalIgnoreCase) ? trimmed.Substring(4).TrimStart() : trimmed;
        }

        public static string PlatformKey(string origin) => "platform:" + (origin ?? "").Trim().ToLowerInvariant();

        // every section starts open except All games, which repeats the whole list; the player's own choice wins
        public static bool IsCollapsed(string key, IReadOnlyDictionary<string, bool> choices) =>
            choices != null && choices.TryGetValue(key, out var collapsed) ? collapsed : key == AllGamesKey;

        // The grid's sections: Curated in the curated order; then one per platform, by heading; then All games. Every
        // section but Curated is alphabetical (byName is already). curatedOnly: the Curated filter, nothing else repeats it.
        public static IReadOnlyList<BrowseSection<T>> Group<T>(IReadOnlyList<T> curated, IReadOnlyList<T> byName, Func<T, string> origin,
            Func<string, string> heading, bool curatedOnly)
        {
            var sections = new List<BrowseSection<T>> { new BrowseSection<T> { Key = CuratedKey, Header = Constants.CuratedSection, Items = curated } };
            if (curatedOnly) return sections;
            sections.AddRange(byName.GroupBy(i => PlatformKey(origin(i)))
                .Select(g => new BrowseSection<T> { Key = g.Key, Header = heading(origin(g.First())), Items = g.ToList() })
                .OrderBy(s => s.Header, StringComparer.CurrentCultureIgnoreCase));
            sections.Add(new BrowseSection<T> { Key = AllGamesKey, Header = Constants.AllGamesSection, Items = byName });
            return sections;
        }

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

        // whole tiles only; a width not laid out yet (0 or NaN) still gives one
        public static int PerRow(double width, double tileWidth) => width > 0 ? Math.Max(1, (int)(width / tileWidth)) : 1;

        public static IReadOnlyList<IReadOnlyList<T>> Rows<T>(IReadOnlyList<T> items, int perRow)
        {
            var rows = new List<IReadOnlyList<T>>();
            for (var i = 0; i < items.Count; i += perRow) rows.Add(items.Skip(i).Take(perRow).ToList());
            return rows;
        }

        // the grid's rows: a heading row before each section's rows of tiles, which a collapsed section leaves out; a
        // section with nothing to show is left out whole
        public static IReadOnlyList<BrowseRow<T>> Sections<T>(IEnumerable<BrowseSection<T>> sections, int perRow, Func<string, bool> collapsed)
        {
            var rows = new List<BrowseRow<T>>();
            foreach (var s in sections.Where(s => s.Items.Count > 0))
            {
                var closed = collapsed(s.Key);
                rows.Add(new BrowseRow<T>(s.Key, s.Header, closed, new T[0]));
                if (!closed) rows.AddRange(Rows(s.Items, perRow).Select(r => new BrowseRow<T>(s.Key, null, false, r)));
            }
            return rows;
        }

        // The tile an arrow key leads to, over the rows of tiles (headings left out). Left and right run on across rows;
        // up and down keep the column, landing on the last tile of a shorter row; at an edge it stays. Row -1 is "none
        // yet", which any key turns into the first tile.
        public static (int Row, int Column) Move(IReadOnlyList<int> rowLengths, int row, int column, int dx, int dy)
        {
            if (rowLengths.Count == 0) return (-1, -1);
            if (row < 0) return (0, 0);
            if (dx > 0)
            {
                if (column + 1 < rowLengths[row]) return (row, column + 1);
                return row + 1 < rowLengths.Count ? (row + 1, 0) : (row, column);
            }
            if (dx < 0)
            {
                if (column > 0) return (row, column - 1);
                return row > 0 ? (row - 1, rowLengths[row - 1] - 1) : (row, column);
            }
            var next = row + dy;
            if (dy == 0 || next < 0 || next >= rowLengths.Count) return (row, column);
            return (next, Math.Min(column, rowLengths[next] - 1));
        }

        // the search box keeps its minimum beside the filters, or the filters go to a second line
        public static bool TopBarOnOneLine(double available, double searchMinWidth, double filtersWidth) =>
            available >= searchMinWidth + filtersWidth;

        // How far down the view starts so that nothing in the window's caption row, which Playnite draws over sidebar
        // views, is under it: the row's bottom, else its buttons', else a typical caption height. Relative to the view's
        // top; 0 when the row ends above it.
        public static double CaptionTop(double? rowBottom, double? buttonsBottom, double fallback) =>
            Math.Max(0, rowBottom ?? buttonsBottom ?? fallback);

        // the first one is the main action
        public static IReadOnlyList<BrowseAction> Actions(bool inLibrary, bool installed, bool updateKnown)
        {
            if (installed)
                return updateKnown
                    ? new[] { BrowseAction.Play, BrowseAction.Update, BrowseAction.ShowInLibrary }
                    : new[] { BrowseAction.Play, BrowseAction.ShowInLibrary };
            return inLibrary
                ? new[] { BrowseAction.Install, BrowseAction.ShowInLibrary }
                : new[] { BrowseAction.AddToLibrary, BrowseAction.Install };
        }

        // the origins the entries come from, as (origin, short name) by name: the same names as the tiles' platform pill
        public static IReadOnlyList<KeyValuePair<string, string>> Platforms(IEnumerable<LibraryEntry> entries)
        {
            return entries.Select(e => e.Origin).Where(o => !string.IsNullOrEmpty(o)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(o => new KeyValuePair<string, string>(o, PlatformMap.ShortName(o)))
                .OrderBy(p => p.Value, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }
}

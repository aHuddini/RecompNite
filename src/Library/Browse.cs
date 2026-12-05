using System;
using System.Collections.Generic;
using System.Linq;
using RecompNite.Common;

namespace RecompNite.Library
{
    public enum BrowseShow { All, Curated, InLibrary, Installed }

    public enum BrowseAction { Install, AddToLibrary, Play, Update, ShowInLibrary }

    // a row of the grid: a section heading (Items empty) or a row of tiles (Header null)
    public class BrowseRow<T>
    {
        public string Header { get; }
        public IReadOnlyList<T> Items { get; }

        public BrowseRow(string header, IReadOnlyList<T> items)
        {
            Header = header;
            Items = items;
        }
    }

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

        // whole tiles only; a width not laid out yet (0 or NaN) still gives one
        public static int PerRow(double width, double tileWidth) => width > 0 ? Math.Max(1, (int)(width / tileWidth)) : 1;

        public static IReadOnlyList<IReadOnlyList<T>> Rows<T>(IReadOnlyList<T> items, int perRow)
        {
            var rows = new List<IReadOnlyList<T>>();
            for (var i = 0; i < items.Count; i += perRow) rows.Add(items.Skip(i).Take(perRow).ToList());
            return rows;
        }

        // the grid's rows: a heading row before each section's rows of tiles; a section with nothing to show is left out
        public static IReadOnlyList<BrowseRow<T>> Sections<T>(IReadOnlyList<T> curated, IReadOnlyList<T> rest, int perRow)
        {
            var rows = new List<BrowseRow<T>>();
            void Add(string header, IReadOnlyList<T> items)
            {
                if (items.Count == 0) return;
                rows.Add(new BrowseRow<T>(header, new T[0]));
                rows.AddRange(Rows(items, perRow).Select(r => new BrowseRow<T>(null, r)));
            }
            Add(Constants.CuratedSection, curated);
            Add(Constants.AllGamesSection, rest);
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

        // How far the top bar keeps from the right edge of its pane so the window's caption buttons, which Playnite draws
        // over sidebar views, cover none of it. All in the pane's coordinates; 0 when they do not overlap the bar.
        public static double CaptionInset(double paneWidth, double barTop, double barBottom, double captionLeft, double captionTop, double captionBottom)
        {
            if (captionBottom <= barTop || captionTop >= barBottom) return 0;
            return Math.Max(0, paneWidth - captionLeft);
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

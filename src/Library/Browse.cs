using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RecompNite.Common;

namespace RecompNite.Library
{
    public enum BrowseShow { All, Curated, InLibrary, Installed, Favorites, New }

    // Manage opens a menu of OpenFolder, SyncLauncher and Uninstall
    public enum BrowseAction { Install, AddToLibrary, RemoveFromLibrary, Play, Update, Manage, ShowInLibrary, OpenFolder, SyncLauncher, Uninstall }

    // the details panel's tabs: the game, or its ports
    public enum BrowseTab { About, Port }

    // A row of the page: a section heading (Items empty), the section's shelf (one sideways row of all its games) or,
    // once the player asks to see them all, a row of the wrapped grid. Key names the section it is in.
    public class BrowseRow<T>
    {
        private static readonly T[] None = new T[0];

        public string Key { get; set; }
        public IReadOnlyList<T> Items { get; set; } = None;
        public bool Shelf { get; set; }

        // a heading's: its name, how many games it holds now, and its two switches
        public string Header { get; set; }
        public bool IsHeading => Header != null;
        public int Count { get; set; }
        public bool Collapsed { get; set; }
        public bool Expanded { get; set; }
        // "Show all" would show more than the shelf does
        public bool CanExpand { get; set; }
        // the one platform chosen in the drop-down: always open, always whole, no switches
        public bool Pinned { get; set; }

        // the page's header, above every section
        public bool Dashboard { get; set; }

        private IReadOnlyList<IReadOnlyList<T>> _columns;
        // a shelf's tiles as its columns, two to a column
        public IReadOnlyList<IReadOnlyList<T>> Columns => Shelf ? _columns ?? (_columns = Browse.ShelfColumns(Items)) : null;
    }

    // one line of tiles the arrow keys move along: a grid row, or the top or bottom tiles of a shelf
    public class BrowseLine<T>
    {
        public BrowseRow<T> Row { get; set; }
        public IReadOnlyList<T> Tiles { get; set; }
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
        public const string InstalledKey = "installed";
        public const string NewKey = "new";
        public const string CuratedKey = "curated";
        public const string CommunityKey = "community";
        public const string YoursKey = "yours";
        public const string RecentKey = "recent";
        public const string AllGamesKey = "all";

        // Tuning: "Updates for your games" holds a fortnight, so a port that releases every week or two stays on it
        // between releases; only the player's games, so it stays short
        public const int RecentDays = 14;

        // the games in the library with a port released in the last RecentDays before now, newest first (ties by name),
        // all of them
        public static IReadOnlyList<T> Yours<T>(IEnumerable<T> items, Func<T, DateTime?> updated, Func<T, string> name,
            Func<T, bool> inLibrary, DateTime now) =>
            Newest(items.Where(inLibrary), updated, name)
                .Where(p => now - p.At <= TimeSpan.FromDays(RecentDays)).Select(p => p.Item).ToList();

        // a game's newest port release, UTC; null when the catalog dates none of its ports
        public static DateTime? Updated(LibraryEntry e) => e.Projects.Select(PortRelease.Latest).Max();

        // when the game was first listed, UTC: the earliest day any source listed one of its ports; null when none is dated.
        // ponytail: only RecompLauncher dates its listings (its catalog's "added"); a source without dates needs RecompNite to
        // keep the day it first saw each port, fed in here the same way
        public static DateTime? Added(LibraryEntry e) => e.Projects.Select(PortRelease.Added).Min();

        // The month whose new games are shown: this one, or last month while this one has none yet (on the 1st).
        // A game is new in the month it was first listed, so a new port of a game listed before is not.
        public static DateTime NewMonth(IEnumerable<DateTime?> added, DateTime now)
        {
            var month = new DateTime(now.Year, now.Month, 1);
            return added.Any(a => InMonth(a, month)) ? month : month.AddMonths(-1);
        }

        public static bool InMonth(DateTime? at, DateTime month) => at != null && at.Value.Year == month.Year && at.Value.Month == month.Month;

        // the games new in the month, newest first (ties by name)
        public static IReadOnlyList<T> New<T>(IEnumerable<T> items, Func<T, DateTime?> added, Func<T, string> name, DateTime month) =>
            Newest(items.Where(i => InMonth(added(i), month)), added, name).Select(p => p.Item).ToList();

        // "New games added (December 2026)"
        public static string NewHeader(DateTime month) => Constants.NewSection + " (" + month.ToString("MMMM yyyy", CultureInfo.InvariantCulture) + ")";

        // the New section's tile pill: "Added Dec 8"
        public static string AddedOn(DateTime added) => "Added " + added.ToString("MMM d", CultureInfo.InvariantCulture);

        // the new games the player has not been told about yet; told: the ones a notification already named
        public static IReadOnlyList<string> Untold(IEnumerable<string> fresh, ICollection<string> told) => fresh.Where(id => !told.Contains(id)).ToList();

        // Tuning: "Recently updated" is the newest few, not a window: ports release constantly, and 14 days held 784 of
        // 1,548 games
        public const int RecentCount = 30;

        // the RecentCount games with the newest port releases, newest first (ties by name); undated ones never
        public static IReadOnlyList<T> Recent<T>(IEnumerable<T> items, Func<T, DateTime?> updated, Func<T, string> name) =>
            Newest(items, updated, name).Take(RecentCount).Select(p => p.Item).ToList();

        // dated items, newest first, ties by name
        private static IEnumerable<(T Item, DateTime At)> Newest<T>(IEnumerable<T> items, Func<T, DateTime?> updated, Func<T, string> name) =>
            items.Select(i => (Item: i, At: updated(i))).Where(p => p.At != null)
                .Select(p => (p.Item, At: p.At.Value))
                .OrderByDescending(p => p.At).ThenBy(p => SortKey(name(p.Item)), StringComparer.CurrentCultureIgnoreCase);

        // the updated shelves' tile pill: whole days since, "today" under one (or ahead, with a clock behind GitHub's)
        public static string UpdatedAgo(DateTime updated, DateTime now)
        {
            var days = Math.Max(0, (int)Math.Floor((now - updated).TotalDays));
            return "Updated " + (days == 0 ? "today" : days + "d ago");
        }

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

        // a shelf is two tiles tall, so it holds two rows' worth on screen
        public const int ShelfHeight = 2;

        // The player's choices per section, kept in one map: closed under the section's key, "Show all" under "full:" and
        // the key. The sections above the platforms start open; the platforms start closed, a list of headings to open from.
        public static bool IsCollapsed(string key, IReadOnlyDictionary<string, bool> choices) =>
            choices != null && choices.TryGetValue(key, out var collapsed) ? collapsed
                : key != InstalledKey && key != NewKey && key != CuratedKey && key != CommunityKey && key != YoursKey && key != RecentKey && key != AllGamesKey;

        public static bool IsExpanded(string key, IReadOnlyDictionary<string, bool> choices) =>
            choices != null && choices.TryGetValue(FullKey(key), out var full) && full;

        public static void SetCollapsed(IDictionary<string, bool> choices, string key, bool collapsed) => choices[key] = collapsed;

        public static void SetExpanded(IDictionary<string, bool> choices, string key, bool expanded) => choices[FullKey(key)] = expanded;

        private static string FullKey(string key) => "full:" + key;

        // The page's sections: Installed first, what can be played now, then the month's new games newest first, Curated in the curated order, Community
        // Discovered by name, Updates for your games and Recently updated newest first, All games, then one per platform, the most games first (ties by heading).
        // Installed and the rest are alphabetical (byName is already). platformOnly: one platform was chosen, and the
        // platform's own section is all there is.
        public static IReadOnlyList<BrowseSection<T>> Group<T>(IReadOnlyList<T> installed, IReadOnlyList<T> fresh, string freshHeader,
            IReadOnlyList<T> curated, IReadOnlyList<T> community, IReadOnlyList<T> yours, IReadOnlyList<T> recent, IReadOnlyList<T> byName, Func<T, string> origin,
            Func<string, string> heading, bool platformOnly)
        {
            var platforms = byName.GroupBy(i => PlatformKey(origin(i)))
                .Select(g => new BrowseSection<T> { Key = g.Key, Header = heading(origin(g.First())), Items = g.ToList() })
                .OrderByDescending(s => s.Items.Count).ThenBy(s => s.Header, StringComparer.CurrentCultureIgnoreCase);
            if (platformOnly) return platforms.ToList();
            return new[]
            {
                new BrowseSection<T> { Key = InstalledKey, Header = Constants.InstalledSection, Items = installed },
                new BrowseSection<T> { Key = NewKey, Header = freshHeader, Items = fresh },
                new BrowseSection<T> { Key = CuratedKey, Header = Constants.CuratedSection, Items = curated },
                new BrowseSection<T> { Key = CommunityKey, Header = Constants.CommunitySection, Items = community },
                new BrowseSection<T> { Key = YoursKey, Header = Constants.YoursSection, Items = yours },
                new BrowseSection<T> { Key = RecentKey, Header = Constants.RecentSection, Items = recent },
                new BrowseSection<T> { Key = AllGamesKey, Header = Constants.AllGamesSection, Items = byName }
            }.Concat(platforms).ToList();
        }

        // search matches the game's name or any of its projects', ignoring case, spaces and punctuation; origin null: any
        public static bool Matches(LibraryEntry e, bool inLibrary, bool installed, string search, BrowseShow show, string origin, bool favorite = false,
            bool isNew = false)
        {
            if (show == BrowseShow.New && !isNew) return false;
            if (show == BrowseShow.Curated && !e.IsCurated) return false;
            if (show == BrowseShow.InLibrary && !inLibrary) return false;
            if (show == BrowseShow.Installed && !installed) return false;
            if (show == BrowseShow.Favorites && !favorite) return false;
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

        // The page's rows: a heading per section, then its games, as one shelf or, shown all or too few to need one,
        // wrapped perRow to a row, so a short section fills its first row before the second; a closed section keeps only its heading, and a section with nothing to show is left out whole. pinned: the
        // sections are always open and whole.
        public static IReadOnlyList<BrowseRow<T>> Sections<T>(IEnumerable<BrowseSection<T>> sections, int perRow,
            Func<string, bool> collapsed, Func<string, bool> expanded, bool pinned)
        {
            var rows = new List<BrowseRow<T>>();
            foreach (var s in sections.Where(s => s.Items.Count > 0))
            {
                var closed = !pinned && collapsed(s.Key);
                var full = pinned || expanded(s.Key);
                rows.Add(new BrowseRow<T>
                {
                    Key = s.Key, Header = s.Header, Count = s.Items.Count, Collapsed = closed, Expanded = full, Pinned = pinned,
                    CanExpand = !pinned && !closed && (full || s.Items.Count > perRow * ShelfHeight)
                });
                if (closed) continue;
                if (full || s.Items.Count <= perRow * ShelfHeight) rows.AddRange(Rows(s.Items, perRow).Select(r => new BrowseRow<T> { Key = s.Key, Items = r }));
                else rows.Add(new BrowseRow<T> { Key = s.Key, Items = s.Items, Shelf = true });
            }
            return rows;
        }

        // down then across, as a two-tile-tall shelf reads
        public static IReadOnlyList<IReadOnlyList<T>> ShelfColumns<T>(IReadOnlyList<T> items) => Rows(items, ShelfHeight);

        // The lines the arrow keys move along, top to bottom: a grid row is one, a shelf is its top tiles then its
        // bottom ones (in a shelf's column order, a tile's column is its index / 2). Rows without tiles are left out.
        public static IReadOnlyList<BrowseLine<T>> Lines<T>(IEnumerable<BrowseRow<T>> rows)
        {
            var lines = new List<BrowseLine<T>>();
            foreach (var row in rows.Where(r => r.Items.Count > 0))
            {
                if (!row.Shelf)
                {
                    lines.Add(new BrowseLine<T> { Row = row, Tiles = row.Items });
                    continue;
                }
                for (var line = 0; line < ShelfHeight && line < row.Items.Count; line++)
                    lines.Add(new BrowseLine<T> { Row = row, Tiles = row.Items.Where((t, i) => i % ShelfHeight == line).ToList() });
            }
            return lines;
        }

        // A sideways swipe or tilt from Windows (positive is a swipe right, which moves the content left), a tile per
        // wheel notch, kept within the shelf
        public static double Swipe(double offset, int delta, double stride, double scrollable) =>
            Math.Max(0, Math.Min(scrollable, offset + delta / 120.0 * stride));

        // the shelf whose bounds hold the point; null when it is not over one
        public static string ShelfAt(System.Windows.Point point, IEnumerable<(string Key, System.Windows.Rect Bounds)> shelves) =>
            shelves.Where(s => s.Bounds.Contains(point)).Select(s => s.Key).FirstOrDefault();

        // A shelf's scroll offset that shows its column at index whole, moving it as little as it can.
        public static double ShelfOffset(int index, double stride, double offset, double viewport)
        {
            var left = index * stride;
            if (left < offset) return left;
            return left + stride > offset + viewport ? left + stride - viewport : offset;
        }

        // the arrows at a shelf's ends: a screen of whole tiles on (direction 1) or back (-1), lined up on a tile
        public static double ShelfPage(double offset, double viewport, double stride, int direction)
        {
            var step = Math.Max(1, Math.Floor(viewport / stride)) * stride;
            return Math.Max(0, Math.Round((offset + direction * step) / stride, MidpointRounding.AwayFromZero) * stride);
        }

        // the first column mostly on screen
        public static int ShelfStart(double offset, double stride) => (int)Math.Round(offset / stride, MidpointRounding.AwayFromZero);

        // The tile an arrow key leads to, over the rows of tiles (headings left out). Left and right run on across rows;
        // up and down keep the place on screen, landing on the last tile of a shorter row; at an edge it stays. starts:
        // each row's first tile on screen, for shelves scrolled sideways; none, all 0. Row -1 is "none yet", which any
        // key turns into the first tile.
        public static (int Row, int Column) Move(IReadOnlyList<int> rowLengths, int row, int column, int dx, int dy, IReadOnlyList<int> starts = null)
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
            int Start(int r) => starts == null ? 0 : starts[r];
            return (next, Math.Max(0, Math.Min(Start(next) + column - Start(row), rowLengths[next] - 1)));
        }

        // the search box keeps its minimum beside the filters, or the filters go to a second line
        public static bool TopBarOnOneLine(double available, double searchMinWidth, double filtersWidth) =>
            available >= searchMinWidth + filtersWidth;

        // How far down the view starts so that nothing in the window's caption row, which Playnite draws over sidebar
        // views, is under it: the row's bottom, else its buttons', else a typical caption height. Relative to the view's
        // top; 0 when the row ends above it.
        public static double CaptionTop(double? rowBottom, double? buttonsBottom, double fallback) =>
            Math.Max(0, rowBottom ?? buttonsBottom ?? fallback);

        // Tuning: Playnite's user score runs 0 to 100; five stars, so 20 a star
        public const int StarCount = 5;
        private const int ScorePerStar = 20;

        // the stars a user score shows: the nearest whole star, so a score set in Playnite such as 73 shows 4; none for no score
        public static int Stars(int? score) =>
            score == null ? 0 : Math.Max(0, Math.Min(StarCount, (int)Math.Round(score.Value / (double)ScorePerStar, MidpointRounding.AwayFromZero)));

        // the user score after star `clicked` (1 to 5) is clicked: that many stars, or none when it is the value shown now
        public static int? ScoreAfterClick(int clicked, int? score) => clicked == Stars(score) ? (int?)null : clicked * ScorePerStar;

        // the tab a game's panel opens on: always About, so every game starts in the same place, but Port when there is
        // nothing to say about the game
        public static BrowseTab OpenTab(bool hasAbout) => hasAbout ? BrowseTab.About : BrowseTab.Port;

        // A platform's case-top strip on a cover width x height, as on the case: across the full width, width / aspect
        // high, starting top (a fraction of the height) down. Pushed, the art starts below the strip; otherwise the
        // strip lies over the top of the art.
        public static (double Top, double Height, double ArtTop) CaseStrip(double width, double height, double aspect, double top, bool push)
        {
            var at = top * height;
            var tall = width / aspect;
            return (at, tall, push ? at + tall : 0);
        }

        // the details panel: its widest, unless that is more than its share of the view; never under its narrowest
        public static double PanelWidth(double view, double narrowest, double widest, double share) =>
            Math.Max(narrowest, Math.Min(widest, view * share));

        // In fixed slots, so a button stays put as the game's state changes: the library toggle, Install or Play (the main
        // action), Update, Show in library. No Remove for an installed game: uninstall first, so no files are left that
        // Playnite no longer knows about.
        public static IReadOnlyList<BrowseAction> Actions(bool inLibrary, bool installed, bool updateKnown)
        {
            var actions = new List<BrowseAction>();
            if (!inLibrary) actions.Add(BrowseAction.AddToLibrary);
            else if (!installed) actions.Add(BrowseAction.RemoveFromLibrary);
            actions.Add(installed ? BrowseAction.Play : BrowseAction.Install);
            if (installed && updateKnown) actions.Add(BrowseAction.Update);
            if (installed) actions.Add(BrowseAction.Manage);
            if (inLibrary) actions.Add(BrowseAction.ShowInLibrary);
            return actions;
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

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using Playnite.SDK;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Library;
using RecompNite.Net;

namespace RecompNite.UI
{
    // one game in the Recomps view
    public class BrowseTile : ObservableObject
    {
        private ImageSource _cover;
        private bool _isCurrent;
        // how many places show the tile now (a game is in its platform's section and in All games); read from the image
        // loader's threads
        private int _shownIn;
        internal bool Realized => Volatile.Read(ref _shownIn) > 0;
        internal void Shown() => Interlocked.Increment(ref _shownIn);
        internal void Hidden() => Interlocked.Decrement(ref _shownIn);
        internal bool CoverLoading;

        public LibraryEntry Entry { get; private set; }
        public RlApp Project { get; private set; }
        public InstallRecord Record { get; private set; }
        public Guid? LibraryId { get; private set; }
        public bool InLibrary => LibraryId != null;
        public bool Installed { get; private set; }
        // its cover is drawn part grey until it is installed
        public bool Muted => !Installed;
        // Playnite's own Favorite and UserScore on the library game; never for a game not in the library
        public bool Favorite { get; private set; }
        public int? Score { get; private set; }
        // a newer release of the installed project, once RecompNite has announced it; null otherwise
        public string UpdateTag { get; private set; }
        public IReadOnlyList<Pill> Pills { get; private set; }
        // the newest release of any of the game's ports, UTC; null when none is dated
        public DateTime? Updated { get; private set; }
        // in the Recently updated section: the pills and how long ago
        public IReadOnlyList<Pill> RecentPills { get; private set; }
        // when the game was first listed, UTC; null when none is dated
        public DateTime? Added { get; private set; }
        // in the New games section: the pills and the day it was added
        public IReadOnlyList<Pill> NewPills { get; private set; }
        // the platform's case-top strip for the cover; null when the platform has none
        public PlatformLabel Label { get; private set; }
        public string Name => Entry.Name;
        public string CoverUrl => GameMetadataMapper.CoverUrl(Entry, Project);
        public string IconUrl => GameMetadataMapper.IconUrl(Entry, Project);

        public ImageSource Cover
        {
            get => _cover;
            set { _cover = value; OnPropertyChanged(); }
        }

        public bool IsCurrent
        {
            get => _isCurrent;
            set { _isCurrent = value; OnPropertyChanged(); }
        }

        // reads where the game stands now; true when its pictures changed with its project
        internal bool Apply(LibraryEntry entry, BrowseHost host, IReadOnlyDictionary<string, LibraryGame> library, BrowseCatalog catalog)
        {
            var first = Entry == null;
            var oldPictures = first ? null : CoverUrl + " " + IconUrl;
            Entry = entry;
            Project = host.CurrentProject(entry);
            Record = host.Installed(Project.Id);
            var inLibrary = library.TryGetValue(entry.GameId, out var game);
            LibraryId = inLibrary ? game.Id : (Guid?)null;
            Installed = inLibrary && game.Installed;
            Favorite = inLibrary && game.Favorite;
            Score = inLibrary ? game.Score : null;
            var tag = Installed ? host.UpdateTag(Project.Id) : null;
            UpdateTag = tag != null && UpdateService.IsUpdate(Record, new GhRelease { TagName = tag }) ? tag : null;
            string platform = null;
            PlatformLabel label = null;
            if (entry.Origin != null) catalog.PlatformNames?.TryGetValue(entry.Origin, out platform);
            if (entry.Origin != null) catalog.Labels?.TryGetValue(entry.Origin, out label);
            Label = label;
            Pills = PillBuilder.ForTile(entry, Project, platform, Record, Installed, UpdateTag, label);
            Updated = Browse.Updated(entry);
            // first: it is what those shelves are about, and a pill that would wrap is the one left out
            RecentPills = Updated == null ? Pills
                : PillBuilder.Lead(new Pill { Text = Browse.UpdatedAgo(Updated.Value, host.Now()), Kind = PillKind.Neutral }, Pills);
            Added = Browse.Added(entry);
            NewPills = Added == null ? Pills : PillBuilder.Lead(new Pill { Text = Browse.AddedOn(Added.Value), Kind = PillKind.Good }, Pills);
            OnPropertyChanged(string.Empty);
            return !first && oldPictures != CoverUrl + " " + IconUrl;
        }
    }

    public class BrowseActionItem
    {
        public BrowseAction Action { get; set; }
        public string Text { get; set; }
        public bool IsMain { get; set; }
    }

    // one port in the panel's Port tab; Selected is the one the panel shows
    public class PortCard
    {
        public ProjectRow Row { get; set; }
        public bool Selected { get; set; }
    }

    // the dashboard's figures
    public class BrowseStats
    {
        public int Games { get; set; }
        public int Platforms { get; set; }
        public int InLibrary { get; set; }
        public int Installed { get; set; }
        public int Favorites { get; set; }
    }

    // one of the panel's five stars; Filled follows the score, or the star the pointer is over
    public class BrowseStar : ObservableObject
    {
        private bool _filled;

        public int Number { get; set; }

        public bool Filled
        {
            get => _filled;
            set { _filled = value; OnPropertyChanged(); }
        }
    }

    // one picture in the panel's strip: the game on IGDB, or the port's README
    public class BrowseShot
    {
        // the picture for the large view
        public string Url { get; set; }
        public ImageSource Thumb { get; set; }
    }

    // the open game's panel
    public class BrowseDetails : ObservableObject
    {
        private readonly BrowseHost _host;
        private ImageSource _hero;
        private ImageSource _shot;
        private IReadOnlyList<BrowseShot> _shots;
        private string _shotsCredit;
        private IReadOnlyList<ReleaseRow> _history;
        private bool _busy;
        private BrowseTab _tab;

        public BrowseTile Tile { get; }
        public IReadOnlyList<BrowseStar> Stars { get; } = Enumerable.Range(1, Browse.StarCount).Select(n => new BrowseStar { Number = n }).ToList();
        public IReadOnlyList<ProjectRow> Projects { get; private set; }
        public ProjectRow Project { get; private set; }
        public IReadOnlyList<PortCard> Cards { get; private set; }

        public BrowseTab Tab
        {
            get => _tab;
            set
            {
                _tab = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsAbout));
                OnPropertyChanged(nameof(IsPort));
            }
        }

        public bool IsAbout => _tab == BrowseTab.About;
        public bool IsPort => _tab == BrowseTab.Port;
        public IReadOnlyList<BrowseActionItem> Actions { get; private set; }
        public GameDescription Description { get; private set; }
        public string HeroUrl => GameMetadataMapper.HeroUrl(Tile.Entry, Tile.Project);

        // the strip's pictures; null while loading and when there are none
        public IReadOnlyList<BrowseShot> Shots
        {
            get => _shots;
            set { _shots = value; OnPropertyChanged(); }
        }

        // who the strip's pictures are from, when they need crediting; null otherwise
        public string ShotsCredit
        {
            get => _shotsCredit;
            set { _shotsCredit = value; OnPropertyChanged(); }
        }

        // the Port tab's update history, newest first; null while loading, offline and when there are no releases
        public IReadOnlyList<ReleaseRow> History
        {
            get => _history;
            set { _history = value; OnPropertyChanged(); }
        }

        // the repo the history was asked for, and all its releases once they came, for "Show all"
        internal string HistoryKey { get; set; }
        internal IReadOnlyList<GhRelease> Releases { get; set; }

        // the picture shown large over the panel; null when none is
        public ImageSource Shot
        {
            get => _shot;
            set { _shot = value; OnPropertyChanged(); }
        }

        public ImageSource Hero
        {
            get => _hero;
            set { _hero = value; OnPropertyChanged(); }
        }

        public bool Busy
        {
            get => _busy;
            set { _busy = value; OnPropertyChanged(); OnPropertyChanged(nameof(Idle)); }
        }

        public bool Idle => !_busy;

        // the game and repo the strip was loaded for
        internal string ShotsKey { get; set; }
        internal string CurrentShotsKey => Project.App.Repo + " " + Description.Igdb;

        public BrowseDetails(BrowseTile tile, BrowseHost host)
        {
            Tile = tile;
            _host = host;
            Refresh();
        }

        public void Refresh()
        {
            Projects = ProjectPickerWindow.RowsFor(Tile.Entry, _host.Installed, false);
            Project = Projects.FirstOrDefault(r => r.App.Id == Tile.Project.Id) ?? Projects[0];
            Cards = Projects.Select(r => new PortCard { Row = r, Selected = r == Project }).ToList();
            Description = GameDescription.For(Tile.Entry, Project.App);
            var actions = Browse.Actions(Tile.InLibrary, Tile.Installed, Tile.UpdateTag != null);
            Actions = actions.Select(a => new BrowseActionItem { Action = a, Text = Label(a), IsMain = a == BrowseAction.Install || a == BrowseAction.Play }).ToList();
            ShowStars();
            OnPropertyChanged(string.Empty);
        }

        // the stars filled up to n, the star the pointer is over; null: the game's own score
        public void ShowStars(int? n = null)
        {
            var filled = n ?? Browse.Stars(Tile.Score);
            foreach (var star in Stars) star.Filled = star.Number <= filled;
        }

        // the Manage button's menu; Sync from RecompLauncher only while it has play time Playnite has not counted
        public IReadOnlyList<BrowseActionItem> ManageItems =>
            new[] { BrowseAction.OpenFolder, BrowseAction.SyncLauncher, BrowseAction.Uninstall }
                .Where(a => a != BrowseAction.SyncLauncher || _host.LauncherHasPlay?.Invoke(Tile.Entry) == true)
                .Select(a => new BrowseActionItem { Action = a, Text = Label(a) }).ToList();

        private static string Label(BrowseAction action)
        {
            switch (action)
            {
                case BrowseAction.Install: return "Install";
                case BrowseAction.AddToLibrary: return "Add to library";
                case BrowseAction.RemoveFromLibrary: return "Remove from library";
                case BrowseAction.Play: return "Play";
                case BrowseAction.Update: return "Update";
                case BrowseAction.Manage: return "Manage";
                case BrowseAction.OpenFolder: return "Open folder";
                case BrowseAction.SyncLauncher: return "Sync from RecompLauncher";
                case BrowseAction.Uninstall: return "Uninstall";
                default: return "Show in library";
            }
        }
    }

    // the Recomps view: every game RecompNite knows, searched and filtered, as rows of tiles
    public class BrowseViewModel : ObservableObject
    {
        // Tuning: what is drawn, in px; covers are 2:3 like Playnite's grid
        public const int CoverWidth = 144;
        public const int CoverHeight = 216;
        // the panel at its widest; narrower, the same shape
        public const int HeroWidth = 560;
        public const int HeroHeight = 316;
        public const int ShotHeight = 110;
        // a README picture narrower than this is a logo, icon or badge, not a screenshot
        private const int MinShotWidth = 300;
        // wider than 32:9 is a title banner, not a screenshot
        private const double MaxShotAspect = 3.6;
        // Tuning: a strip the player can scroll in one or two flicks
        private const int MaxShots = 8;
        // Tuning: the Port tab's update history, the newest few releases; "Show all" opens the rest
        private const int HistoryCount = 5;
        // IGDB's terms ask for credit where its pictures are shown
        private const string IgdbCredit = "Screenshots: IGDB";

        private static readonly IReadOnlyList<BrowseRow<BrowseTile>> NoRows = new List<BrowseRow<BrowseTile>>();
        private const string DashboardKey = "dashboard";
        private static readonly KeyValuePair<string, string> AllPlatforms = new KeyValuePair<string, string>("", "All platforms");

        private readonly BrowseHost _host;
        private List<BrowseTile> _all = new List<BrowseTile>();
        private List<BrowseTile> _shown = new List<BrowseTile>();
        private IReadOnlyList<BrowseLine<BrowseTile>> _lines = new List<BrowseLine<BrowseTile>>();
        private int _perRow = 1;
        private string _search = "";
        // the month the New games section and filter show
        private DateTime _newMonth;
        private string _origin = "";
        private BrowseShow _show;
        private BrowseTile _current;
        private BrowseDetails _details;
        private string _status;
        private bool _loading;
        private IReadOnlyDictionary<string, string> _platformNames;
        private BrowseCatalog _catalog = new BrowseCatalog();
        private string _currentKey;
        // the Installed and Updates for your games shelves the rows were built with
        private IReadOnlyList<BrowseTile> _installed = new BrowseTile[0];
        private IReadOnlyList<BrowseTile> _yours = new BrowseTile[0];
        private readonly Dictionary<string, bool> _choices;
        // each shelf's first tile on screen, by section, for up and down; cleared with the rows
        private readonly Dictionary<string, int> _starts = new Dictionary<string, int>();
        // the panel tab the player last chose, this session

        public BrowseViewModel(BrowseHost host)
        {
            _host = host;
            _choices = new Dictionary<string, bool>(_host.LoadCollapsed?.Invoke() ?? new Dictionary<string, bool>());
            // the platform strips across the covers' tops, at the height a tile's cover draws them
            LabelPictures.Fetch = label => _host.Images.GetAsync(new[] { label.Url }, 1, Pixels((int)Math.Ceiling(CoverWidth / label.Aspect)), () => true);
        }

        public bool HasGames => _all.Count > 0;
        // section headings and rows of tiles
        public IReadOnlyList<BrowseRow<BrowseTile>> Rows { get; private set; } = NoRows;
        public IReadOnlyList<KeyValuePair<string, string>> Platforms { get; private set; } = new[] { AllPlatforms };
        public BrowseStats Stats { get; private set; } = new BrowseStats();

        // shown instead of the grid while there is nothing to show
        public string Status
        {
            get => _status;
            private set { _status = value; OnPropertyChanged(); }
        }

        public string Search
        {
            get => _search;
            set { _search = value ?? ""; Refilter(); }
        }

        public string Origin
        {
            get => _origin;
            set { _origin = value ?? ""; Refilter(); }
        }

        public BrowseShow Show
        {
            get => _show;
            set { _show = value; Refilter(); }
        }

        // the player changed the search or a filter: the page starts again from the top
        public event Action Refiltered;

        private void Refilter()
        {
            Filter();
            Refiltered?.Invoke();
        }

        public BrowseDetails Details
        {
            get => _details;
            private set { _details = value; OnPropertyChanged(); }
        }

        public BrowseTile Current => _current;

        // device pixels per DIP where the view is shown; pictures are decoded at the size they are drawn
        public double PixelScale { get; set; } = 1;

        private int Pixels(int dips) => (int)Math.Ceiling(dips * Math.Max(1, PixelScale));

        // the catalog the plugin has, or loads it; off the UI thread
        public async Task LoadAsync()
        {
            if (_loading) return;
            _loading = true;
            if (!HasGames) Status = "Loading…";
            BrowseCatalog catalog = null;
            try { catalog = await Task.Run(() => _host.Load(CancellationToken.None)); }
            catch (Exception) { }
            finally { _loading = false; }
            if (catalog?.Entries == null) Status = HasGames ? null : "The catalog is not available.";
            else SetCatalog(catalog);
        }

        // a new list of games; tiles of games still listed keep their pictures
        public void SetCatalog(BrowseCatalog catalog)
        {
            _platformNames = catalog.PlatformNames;
            _catalog = catalog;
            var old = _all.GroupBy(t => t.Entry.GameId).ToDictionary(g => g.Key, g => g.First());
            var library = _host.Library();
            _all = Browse.Order(catalog.Entries).Select(e =>
            {
                var tile = old.TryGetValue(e.GameId, out var known) ? known : new BrowseTile();
                Apply(tile, e, library);
                return tile;
            }).ToList();
            Platforms = new[] { AllPlatforms }.Concat(Browse.Platforms(catalog.Entries)).ToList();
            OnPropertyChanged(nameof(Platforms));
            Status = null;
            CountStats();
            Filter(true);
            if (_details != null) Open(_all.FirstOrDefault(t => t.Entry.GameId == _details.Tile.Entry.GameId));
        }

        // the library or an install changed
        public void RefreshState()
        {
            if (!HasGames) return;
            var library = _host.Library();
            foreach (var tile in _all) Apply(tile, tile.Entry, library);
            CountStats();
            // an install or a game added to the library changes Installed or Updates for your games, though not what is shown
            Filter(!Installed().SequenceEqual(_installed) || !Yours().SequenceEqual(_yours));
            var details = _details;
            if (details == null) return;
            var hero = details.HeroUrl;
            details.Refresh();
            // another project has its own pictures
            if (details.HeroUrl != hero)
            {
                details.Hero = null;
                LoadHero(details);
            }
            if (details.CurrentShotsKey != details.ShotsKey)
            {
                details.Shots = null;
                details.ShotsCredit = null;
                LoadShots(details);
            }
            LoadHistory(details);
        }

        private void Apply(BrowseTile tile, LibraryEntry entry, IReadOnlyDictionary<string, LibraryGame> library)
        {
            if (!tile.Apply(entry, _host, library, _catalog)) return;
            tile.Cover = null;
            if (tile.Realized) LoadCover(tile);
        }

        private void Filter(bool force = false)
        {
            var origin = _origin.Length == 0 ? null : _origin;
            // curated first already, so the curated section is the start of the list
            _newMonth = Browse.NewMonth(_all.Select(t => t.Added), _host.Now());
            var shown = _all.Where(t => Browse.Matches(t.Entry, t.InLibrary, t.Installed, _search, _show, origin, t.Favorite,
                Browse.InMonth(t.Added, _newMonth))).ToList();
            if (!force && shown.SequenceEqual(_shown)) return;
            _shown = shown;
            BuildRows();
        }

        // true when the rows changed
        public bool SetPerRow(int perRow)
        {
            if (perRow == _perRow) return false;
            _perRow = perRow;
            BuildRows();
            return true;
        }

        private void BuildRows()
        {
            var onePlatform = _origin.Length > 0;
            _installed = Installed();
            _yours = Yours();
            var sections = Browse.Group(_installed, Browse.New(_shown, t => t.Added, t => t.Name, _newMonth), Browse.NewHeader(_newMonth),
                _shown.Where(t => t.Entry.IsCurated).ToList(), Browse.ByName(_shown.Where(t => t.Entry.HasCommunity), t => t.Name).ToList(), _yours, Browse.Recent(_shown, t => t.Updated, t => t.Name),
                Browse.ByName(_shown, t => t.Name).ToList(), t => t.Entry.Origin, PlatformHeading, onePlatform);
            Rows = Browse.Sections(sections, _perRow, key => Browse.IsCollapsed(key, _choices), key => Browse.IsExpanded(key, _choices), onePlatform);
            if (HasGames) Rows = new[] { new BrowseRow<BrowseTile> { Key = DashboardKey, Dashboard = true } }.Concat(Rows).ToList();
            _starts.Clear();
            _lines = Browse.Lines(Rows);
            OnPropertyChanged(nameof(Rows));
            OnPropertyChanged(nameof(NothingFound));
        }

        private IReadOnlyList<BrowseTile> Installed() => Browse.ByName(_shown.Where(t => t.Installed), t => t.Name).ToList();

        private IReadOnlyList<BrowseTile> Yours() =>
            Browse.Yours(_shown, t => t.Updated, t => t.Name, t => t.InLibrary, _host.Now());

        // the dashboard's figures: the whole catalog and library, whatever the filters
        private void CountStats()
        {
            Stats = new BrowseStats
            {
                Games = _all.Count, Platforms = Platforms.Count - 1,
                InLibrary = _all.Count(t => t.InLibrary), Installed = _all.Count(t => t.Installed), Favorites = _all.Count(t => t.Favorite)
            };
            OnPropertyChanged(nameof(Stats));
        }

        // a search that found no game: the dashboard offers to suggest one
        public bool NothingFound => _search.Trim().Length > 0 && _shown.Count == 0;

        // a link on the dashboard, in the default browser; only RecompLauncher's own sites
        public void Visit(string url)
        {
            var safe = SafeUrl.Https(url, "recomplauncher.com", "github.com", "recomphaven.com", "igdb.com");
            if (safe != null) _host.OpenUrl?.Invoke(safe);
        }

        // The port's project page. Some projects run their own server, so no list of hosts can hold it; the address is
        // built from checked parts (see RepoAddress).
        public void VisitProject()
        {
            var url = _details?.Project?.RepoUrl;
            if (url != null) _host.OpenUrl?.Invoke(url);
        }

        // the platform's name from the catalog, else its short name
        private string PlatformHeading(string origin) =>
            origin != null && _platformNames != null && _platformNames.TryGetValue(origin, out var name) && !string.IsNullOrWhiteSpace(name)
                ? name.Trim() : PlatformMap.ShortName(origin) ?? "Other";

        // a section heading clicked: open or closed, remembered for next time
        public void Toggle(string key)
        {
            Browse.SetCollapsed(_choices, key, !Browse.IsCollapsed(key, _choices));
            _host.SaveCollapsed?.Invoke(_choices);
            BuildRows();
        }

        // "Show all" or "Show less": the whole section wrapped, or its shelf; remembered for next time
        public void ToggleFull(string key)
        {
            Browse.SetExpanded(_choices, key, !Browse.IsExpanded(key, _choices));
            _host.SaveCollapsed?.Invoke(_choices);
            BuildRows();
        }

        // a shelf scrolled sideways: where up and down land in it
        public void ShelfScrolled(string key, int start) => _starts[key] = start;

        // The row holding the current tile, to bring into view; null when there is none. A game shows in more than one
        // section: the one it was picked in, while that is still on screen.
        public BrowseRow<BrowseTile> CurrentRow() => CurrentLine()?.Row;

        private BrowseLine<BrowseTile> CurrentLine()
        {
            if (_current == null) return null;
            return _lines.FirstOrDefault(l => l.Row.Key == _currentKey && l.Tiles.Contains(_current))
                ?? _lines.FirstOrDefault(l => l.Tiles.Contains(_current));
        }

        // an arrow key, over the lines of tiles (a shelf's top and bottom tiles are two; headings are never current); the
        // open panel follows the current tile
        public BrowseRow<BrowseTile> Move(int dx, int dy)
        {
            var line = CurrentLine();
            var at = line == null ? -1 : _lines.ToList().IndexOf(line);
            var (r, c) = Browse.Move(_lines.Select(l => l.Tiles.Count).ToList(), at, at < 0 ? -1 : line.Tiles.TakeWhile(t => t != _current).Count(), dx, dy,
                _lines.Select(l => l.Row.Shelf && _starts.TryGetValue(l.Row.Key, out var start) ? start : 0).ToList());
            if (r < 0) return null;
            var tile = _lines[r].Tiles[c];
            if (_details != null) Open(tile, _lines[r].Row.Key);
            else SetCurrent(tile, _lines[r].Row.Key);
            return _lines[r].Row;
        }

        private void SetCurrent(BrowseTile tile, string sectionKey)
        {
            if (_current != null) _current.IsCurrent = false;
            _current = tile;
            _currentKey = sectionKey;
            if (tile != null) tile.IsCurrent = true;
        }

        // sectionKey: the section the tile was picked in; null keeps the one it is current in
        public void Open(BrowseTile tile, string sectionKey = null)
        {
            SetCurrent(tile, sectionKey ?? (tile == _current ? _currentKey : null));
            if (tile == null)
            {
                Details = null;
                return;
            }
            if (_details?.Tile == tile)
            {
                _details.Refresh();
                return;
            }
            var details = new BrowseDetails(tile, _host);
            details.Tab = Browse.OpenTab(details.Description.HasAbout);
            Details = details;
            LoadHero(details);
            LoadShots(details);
            LoadHistory(details);
        }

        public void OpenCurrent()
        {
            if (_current != null) Open(_current);
        }

        public void Close() => Details = null;

        public void ShowTab(BrowseTab tab)
        {
            if (_details == null) return;
            _details.Tab = tab;
            LoadHistory(_details);
        }

        // The Port tab's update history, fetched once that tab shows a port (never for tiles or the whole catalog);
        // offline or rate-limited it just stays away. A project's own server is not contacted just for looking at its port.
        private async void LoadHistory(BrowseDetails details)
        {
            var repo = details.Project.App.Repo;
            if (!details.IsPort || _host.Releases == null || details.HistoryKey == repo || RepoAddress.Parse(repo)?.Host == RepoHost.Forgejo) return;
            details.HistoryKey = repo;
            details.History = null;
            details.Releases = null;
            IReadOnlyList<GhRelease> releases;
            try { releases = await _host.Releases(repo, CancellationToken.None); }
            catch (Exception) { return; }
            if (Details != details || details.HistoryKey != repo) return;
            // the excerpts read the release notes, untrusted text: off the UI thread
            var rows = await Task.Run(() => ReleaseRow.Build(releases, HistoryCount));
            if (rows.Count == 0 || Details != details || details.HistoryKey != repo) return;
            details.Releases = releases;
            details.History = rows.Take(HistoryCount).ToList();
        }

        // "Show all" under the update history: every release, in the history window
        public void ShowHistory()
        {
            var details = _details;
            if (details?.Releases != null) _host.ShowHistory?.Invoke(details.Tile.Entry, details.Project.App, details.Releases);
        }

        public void Realize(BrowseTile tile)
        {
            tile.Shown();
            if (tile.Cover == null && !tile.CoverLoading) LoadCover(tile);
        }

        public void Unrealize(BrowseTile tile) => tile.Hidden();

        private async void LoadCover(BrowseTile tile)
        {
            tile.CoverLoading = true;
            var url = tile.CoverUrl;
            ImageSource image;
            var library = tile.LibraryId is Guid id ? _host.LibraryCover?.Invoke(id) : null;
            try { image = await _host.Images.CoverAsync(new[] { url, tile.IconUrl }, library, Pixels(CoverWidth), Pixels(CoverHeight), () => tile.Realized); }
            finally { tile.CoverLoading = false; }
            // a project chosen meanwhile has its own cover
            if (image != null && url == tile.CoverUrl) tile.Cover = image;
        }

        // The strip, fetched when the panel opens: the game's screenshots on IGDB, else the port's README pictures. Any
        // failure just means the next source, then no strip.
        private async void LoadShots(BrowseDetails details)
        {
            var key = details.CurrentShotsKey;
            details.ShotsKey = key;
            bool Current() => Details == details && details.ShotsKey == key;
            var shots = await IgdbShots(details.Description.Igdb, Current);
            var credit = shots.Count > 0 ? IgdbCredit : null;
            if (shots.Count == 0 && Current()) shots = await ReadmeShots(details.Project.App.Repo, Current);
            if (!Current() || shots.Count == 0) return;
            details.ShotsCredit = credit;
            details.Shots = shots;
        }

        private async Task<List<BrowseShot>> IgdbShots(long? id, Func<bool> current)
        {
            if (id == null || _host.Igdb == null) return new List<BrowseShot>();
            IReadOnlyList<IgdbImage> images;
            try { images = await _host.Igdb(id.Value, CancellationToken.None); }
            catch (Exception) { return new List<BrowseShot>(); }
            if (!current()) return new List<BrowseShot>();
            // IGDB's are screenshots, never logos: no smallest width
            return await Thumbs(images.Take(MaxShots).Select(i => (Igdb.ThumbUrl(i.Id), Igdb.LargeUrl(i))).ToList(), 0, current);
        }

        private async Task<List<BrowseShot>> ReadmeShots(string repo, Func<bool> current)
        {
            var addresses = ReadmeImages.ReadmeUrls(repo);
            if (addresses == null || _host.Readme == null) return new List<BrowseShot>();
            string readme;
            try { readme = await _host.Readme(addresses, CancellationToken.None); }
            catch (Exception) { return new List<BrowseShot>(); }
            var urls = await Task.Run(() => ReadmeImages.Extract(readme, repo));
            if (urls.Count == 0 || !current()) return new List<BrowseShot>();
            return await Thumbs(urls.Select(u => (u, u)).ToList(), MinShotWidth, current);
        }

        // the pictures that decode, at the strip's height; a title banner is left out
        private async Task<List<BrowseShot>> Thumbs(IReadOnlyList<(string Thumb, string Large)> urls, int minWidth, Func<bool> current)
        {
            var thumbs = await Task.WhenAll(urls.Select(u => _host.Images.GetAsync(new[] { u.Thumb }, 1, Pixels(ShotHeight), current, minWidth)));
            return urls.Zip(thumbs, (u, t) => new BrowseShot { Url = u.Large, Thumb = t })
                .Where(s => s.Thumb != null && s.Thumb.Width <= MaxShotAspect * s.Thumb.Height).ToList();
        }

        // a screenshot clicked: shown large over the panel
        public async void ShowShot(BrowseShot shot)
        {
            var details = _details;
            if (details == null) return;
            var image = await _host.Images.GetAsync(new[] { shot.Url }, Pixels(HeroWidth), 1, () => Details == details);
            if (Details == details) details.Shot = image;
        }

        private async void LoadHero(BrowseDetails details)
        {
            var image = await _host.Images.GetAsync(new[] { details.HeroUrl }, Pixels(HeroWidth), Pixels(HeroHeight), () => Details == details);
            if (Details == details) details.Hero = image;
        }

        // the view was closed: pictures go, and come back from the disk cache when it opens again
        public void ReleaseImages()
        {
            Details = null;
            _host.Images.Clear();
            foreach (var tile in _all) tile.Cover = null;
        }

        public Task RunAsync(BrowseAction action) => Busy(d => _host.Run(action, d.Tile.Entry));

        // ♥ clicked: the game added to the library first when it is not there
        public Task ToggleFavoriteAsync() => Busy(d => _host.SetFavorite(d.Tile.Entry, !d.Tile.Favorite));

        // star `number` clicked: that many stars, or none when it is the value shown
        public Task RateAsync(int number) => Busy(d => _host.SetScore(d.Tile.Entry, Browse.ScoreAfterClick(number, d.Tile.Score)));

        private async Task Busy(Func<BrowseDetails, Task> work)
        {
            var details = _details;
            if (details == null || details.Busy) return;
            details.Busy = true;
            try { await work(details); }
            finally { details.Busy = false; }
            RefreshState();
        }

        // when the player backs out, the panel shows the project it had
        public void ChooseProject(ProjectRow row)
        {
            var details = _details;
            // a row picked just before another game opened is not this game's
            if (details == null || row == null || row.App.Id == details.Tile.Project.Id || !details.Projects.Contains(row)) return;
            if (_host.ChooseProject(details.Tile.Entry, row.App)) RefreshState();
            else details.Refresh();
        }
    }
}

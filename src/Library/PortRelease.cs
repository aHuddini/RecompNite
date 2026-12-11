using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RecompNite.Catalog;

namespace RecompNite.Library
{
    // a port's own release dates from the catalog; the game's release date is in its about data, not here
    public static class PortRelease
    {
        // Tuning: remote text on one line of the Port tab; real authors run to about 25 characters
        private const int MaxAuthor = 60;

        // the port's latest release, UTC: released_at, else the day in released; null when the catalog has neither
        public static DateTime? Latest(RlApp app) => Date(app?.ReleasedAt) ?? Date(app?.Released);

        // the day the port's source listed it, UTC (RecompLauncher's catalog "added"); null when the source has none
        public static DateTime? Added(RlApp app) => Date(app?.Added);

        // "First release 2026-10-04 · Latest v0.1.6 on 2026-11-13 · 7 releases", any part the catalog lacks left out;
        // empty when it has none
        public static string Facts(RlApp app)
        {
            var parts = new List<string>();
            var first = Date(app.First);
            if (first != null) parts.Add("First release " + Day(first.Value));
            var tag = Trimmed(app.Tag) ?? Trimmed(app.Version);
            var latest = Latest(app);
            if (tag != null || latest != null)
                parts.Add("Latest " + (tag ?? "release") + (latest != null ? " on " + Day(latest.Value) : ""));
            if (app.Releases > 0) parts.Add(app.Releases.ToString("N0", CultureInfo.CurrentCulture) + (app.Releases == 1 ? " release" : " releases"));
            return string.Join(" · ", parts);
        }

        // the Port tab's tiles: stars, latest release, first release; any the catalog lacks left out
        public static IReadOnlyList<Fact> Tiles(RlApp app)
        {
            var tiles = new List<Fact>();
            if (app.Stars > 0) tiles.Add(new Fact { Label = "Stars", Value = app.Stars.ToString("N0", CultureInfo.CurrentCulture) });
            var tag = Trimmed(app.Tag) ?? Trimmed(app.Version);
            var latest = Latest(app);
            if (tag != null || latest != null)
                tiles.Add(new Fact { Label = "Latest", Value = string.Join(" · ", new[] { tag, latest == null ? null : Day(latest.Value) }.Where(p => p != null)) });
            var first = Date(app.First);
            if (first != null) tiles.Add(new Fact { Label = "First release", Value = Day(first.Value) });
            return tiles;
        }

        // who makes the port: the catalog's author on one line, else the owner of its GitHub repo; null when neither
        public static string Author(RlApp app)
        {
            var author = app?.Author == null ? null : string.Join(" ", app.Author.Split(new char[0], StringSplitOptions.RemoveEmptyEntries));
            if (!string.IsNullOrEmpty(author)) return author.Length <= MaxAuthor ? author : author.Substring(0, MaxAuthor - 1) + "…";
            return SafeUrl.GitHubRepo(app?.Repo) == null ? null : app.Repo.Trim().Split('/')[0];
        }

        private static string Day(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static string Trimmed(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private static DateTime? Date(string s) =>
            DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
                ? date : (DateTime?)null;
    }
}

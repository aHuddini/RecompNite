using System;
using System.Collections.Generic;
using System.Globalization;
using RecompNite.Catalog;

namespace RecompNite.Library
{
    // a port's own release dates from the catalog; the game's release date is in its about data, not here
    public static class PortRelease
    {
        // the port's latest release, UTC: released_at, else the day in released; null when the catalog has neither
        public static DateTime? Latest(RlApp app) => Date(app?.ReleasedAt) ?? Date(app?.Released);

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

        private static string Day(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static string Trimmed(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private static DateTime? Date(string s) =>
            DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
                ? date : (DateTime?)null;
    }
}

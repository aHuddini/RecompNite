using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RecompNite.Net;

namespace RecompNite.Library
{
    // one release as the history window shows it; the body is shown as it was written, never rendered
    public class ReleaseRow
    {
        public string Tag { get; private set; }
        public string Date { get; private set; }
        // null when the name only repeats the tag
        public string Title { get; private set; }
        public string Body { get; private set; }
        public bool Prerelease { get; private set; }
        // the body's first lines as plain text, for the panel; null when it has none
        public string Excerpt => ReleaseNotes.Excerpt(Body);
        public string Heading => Tag + (Date.Length > 0 ? " · " + Date : "") + (Prerelease ? " · Pre-release" : "");

        // newest first; drafts are not public releases
        public static List<ReleaseRow> Build(IEnumerable<GhRelease> releases) =>
            (releases ?? new GhRelease[0]).Where(r => r != null && !r.Draft)
                .OrderByDescending(r => r.PublishedAt ?? DateTime.MinValue)
                .Select(r => new ReleaseRow
                {
                    Tag = r.TagName ?? "",
                    Date = r.PublishedAt?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                    Title = string.IsNullOrWhiteSpace(r.Name) || string.Equals(r.Name.Trim(), r.TagName?.Trim(), StringComparison.OrdinalIgnoreCase) ? null : r.Name.Trim(),
                    Body = (r.Body ?? "").Trim(),
                    Prerelease = r.Prerelease
                }).ToList();
    }
}

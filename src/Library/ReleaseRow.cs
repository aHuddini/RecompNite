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
        // the body's first lines as plain text, for the panel; null when it has none or was not asked for
        public string Excerpt { get; private set; }
        public string Heading => Tag + (Date.Length > 0 ? " · " + Date : "") + (Prerelease ? " · Pre-release" : "");

        // newest first; drafts are not public releases. excerpts: how many of the newest get an Excerpt; it reads
        // untrusted text, so the caller runs this off the UI thread when it asks for any.
        public static List<ReleaseRow> Build(IEnumerable<GhRelease> releases, int excerpts = 0) =>
            (releases ?? new GhRelease[0]).Where(r => r != null && !r.Draft)
                .OrderByDescending(r => r.PublishedAt ?? DateTime.MinValue)
                .Select((r, i) => new ReleaseRow
                {
                    Tag = r.TagName ?? "",
                    Date = r.PublishedAt?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                    Title = string.IsNullOrWhiteSpace(r.Name) || string.Equals(r.Name.Trim(), r.TagName?.Trim(), StringComparison.OrdinalIgnoreCase) ? null : r.Name.Trim(),
                    Body = (r.Body ?? "").Trim(),
                    Prerelease = r.Prerelease,
                    Excerpt = i < excerpts ? ReleaseNotes.Excerpt(r.Body) : null
                }).ToList();
    }
}

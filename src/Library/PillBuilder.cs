using System;
using System.Collections.Generic;
using System.Linq;
using RecompNite.Catalog;
using RecompNite.Common;
using RecompNite.Install;
using RecompNite.Net;

namespace RecompNite.Library
{
    public enum PillKind { Neutral, Good, Info, Warn, Bad }

    public class Pill
    {
        public string Text { get; set; }
        public PillKind Kind { get; set; }
        public string Tooltip { get; set; }
        // the platform's case-top strip: once the cover shows it, this pill gives way to it
        public PlatformLabel Label { get; set; }
        // S to D: a RecompHaven grade, drawn in that grade's colours
        public string Grade { get; set; }
    }

    public static class PillBuilder
    {
        private static readonly string[] StatusWarnings = { "ended", "abandoned", "paused" };

        public static IReadOnlyList<Pill> For(LibraryEntry e, RlApp project, InstallRecord installed, string latestTag, bool delisted = false)
        {
            var pills = new List<Pill>();
            void Add(string text, PillKind kind, string tip = null) => pills.Add(new Pill { Text = text, Kind = kind, Tooltip = tip });

            Add(e.IsCurated ? "Curated" : Constants.FullListSourceName, e.IsCurated ? PillKind.Good : PillKind.Neutral,
                e.IsCurated ? "Picked by RecompNite" : "From the RecompLauncher catalog");

            if (project.Id == e.DefaultProjectId) Add("Recommended", PillKind.Good, RecommendedReason(e) ?? "The project RecompNite suggests for this game");

            var rating = Rating(e);
            if (rating != null) pills.Add(rating);
            var players = Players(e);
            if (players != null) pills.Add(players);
            var grade = Grade(project);
            if (grade != null) pills.Add(grade);

            pills.Add(Ai(e, project));

            var multiplayer = MultiplayerText(MultiplayerClassifier.Classify(project, e.Curated));
            if (multiplayer != null) Add(multiplayer, PillKind.Info);

            var scan = ScanPolicy.Evaluate(project);
            var file = Installability.Windows(project.Files);
            // installed: what was checked at install or update; not installed: what the catalog makes checkable
            if (installed != null ? installed.Checked : scan == ScanVerdict.Clear && !string.IsNullOrEmpty(file?.Sha256))
                Add("Checked", PillKind.Good, installed != null ? "The installed download matched the catalog checksum"
                    : "The download is checked against the catalog checksum");
            if (scan == ScanVerdict.Block) pills.Add(ScanRed());
            else if (scan == ScanVerdict.Warn) Add("Scan: not clear", PillKind.Warn, "This download has no clear malware scan result");

            var status = (project.Status ?? "").Trim();
            foreach (var s in StatusWarnings)
                if (string.Equals(status, s, StringComparison.OrdinalIgnoreCase))
                    Add(char.ToUpperInvariant(s[0]) + s.Substring(1), PillKind.Warn, project.StatusNote);
            if (project.Archived == true) Add("Archived", PillKind.Warn, "The project's repository is archived");

            if (delisted) Add(Constants.DelistedLabel, PillKind.Warn, "RecompLauncher no longer lists this game");

            if (!string.IsNullOrEmpty(latestTag) && UpdateService.IsUpdate(installed, new GhRelease { TagName = latestTag }))
                Add("Update " + (string.IsNullOrEmpty(installed.Tag) ? "" : installed.Tag + " ") + "→ " + latestTag, PillKind.Info, "A newer release is available");

            return pills;
        }

        // what a tile shows: the platform the port comes from, "Flagged" when the scan flagged the project's download,
        // then "Update" when there is one. In the library and installed are the cover's corner badge. The tile drops a
        // pill that does not fit, so Flagged wins over Update. Ratings and AI use are in the panel.
        // label: the platform's case-top strip, which replaces the platform pill once the cover shows it
        public static IReadOnlyList<Pill> ForTile(LibraryEntry e, RlApp project, string platformName, InstallRecord record, bool installed, string latestTag,
            PlatformLabel label = null)
        {
            var pills = new List<Pill>();
            var platform = PlatformMap.ShortName(e.Origin);
            if (platform != null) pills.Add(new Pill { Text = platform, Kind = PillKind.Neutral, Tooltip = string.IsNullOrWhiteSpace(platformName) ? null : platformName, Label = label });
            if (ScanPolicy.Evaluate(project) == ScanVerdict.Block)
            {
                var red = ScanRed();
                red.Text = "Flagged";
                pills.Add(red);
            }
            if (installed && !string.IsNullOrEmpty(latestTag) && UpdateService.IsUpdate(record, new GhRelease { TagName = latestTag }))
                pills.Add(new Pill { Text = "Update", Kind = PillKind.Info, Tooltip = latestTag });
            return pills;
        }
        private static Pill Rating(LibraryEntry e) => string.IsNullOrWhiteSpace(e.Curated?.Rating) ? null
            : new Pill { Text = e.Curated.Rating.Trim(), Kind = PillKind.Info, Tooltip = "Rated by RecompNite" };

        private static Pill Players(LibraryEntry e)
        {
            var score = PlayerScore.Parse(e.Title?.Why);
            return score == null ? null : new Pill { Text = score + "% positive on RecompLauncher", Kind = PillKind.Info, Tooltip = "Player rating from RecompLauncher" };
        }

        // always named as RecompHaven's: RecompNite never grades ports itself
        public static Pill Grade(RlApp project)
        {
            var h = project.Haven;
            if (h?.Grade == null) return null;
            var letter = h.Quality.Trim().ToUpperInvariant();
            var stage = (h.Stage ?? "").Trim();
            return new Pill
            {
                Text = Constants.HavenSourceName + ": " + letter + " · " + h.Grade, Kind = PillKind.Info, Grade = letter,
                Tooltip = "Graded by RecompHaven" + (stage.Length == 0 ? "" : " · " + char.ToUpperInvariant(stage[0]) + stage.Substring(1))
            };
        }

        // neutral only when not stated
        private static Pill Ai(LibraryEntry e, RlApp project)
        {
            var ai = AiUsageFormatter.Describe(project, e.Curated);
            return new Pill
            {
                Text = ai.PillText, Tooltip = ai.Sentence,
                Kind = ai.Source == AiSource.NotStated ? PillKind.Neutral : ai.Uses.Count == 0 ? PillKind.Good : PillKind.Info
            };
        }

        private static Pill ScanRed() => new Pill { Text = "Scan: red", Kind = PillKind.Bad, Tooltip = "The malware scan flagged this download" };

        // why the default project is recommended: RecompNite's note, else RecompLauncher's reason; null when neither says
        public static string RecommendedReason(LibraryEntry e)
        {
            if (!string.IsNullOrWhiteSpace(e.Curated?.Note)) return e.Curated.Note.Trim();
            return string.IsNullOrWhiteSpace(e.Title?.Why) ? null : e.Title.Why.Trim();
        }

        internal static string MultiplayerText(Multiplayer m)
        {
            switch (m)
            {
                case Multiplayer.Online: return "Online";
                case Multiplayer.Local: return "Local";
                case Multiplayer.Both: return "Online + Local";
                case Multiplayer.Unspecified: return "Multiplayer";
                default: return null;
            }
        }
    }
}

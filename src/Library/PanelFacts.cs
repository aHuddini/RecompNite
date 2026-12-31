using System;
using System.Collections.Generic;
using System.Globalization;
using RecompNite.Catalog;
using RecompNite.Common;

namespace RecompNite.Library
{
    // one labelled fact in the panel's tiles: "Developer" over "Nintendo EAD"
    public class Fact
    {
        public string Label { get; set; }
        public string Value { get; set; }
    }

    // a score as a badge, always named for whoever gave it: "98% Positive · RecompLauncher", "S Definitive · RecompHaven"
    public class ScoreBadge
    {
        public string Score { get; set; }
        public string Label { get; set; }
        public string Source { get; set; }
        public string Tooltip { get; set; }
        // S to D: drawn in that grade's colours; null for a plain badge
        public string Grade { get; set; }
        // where a click goes; null when nowhere
        public string Url { get; set; }
    }

    public static class ScoreBadges
    {
        // the port's scores: RecompLauncher's players, then RecompHaven's grade
        public static IReadOnlyList<ScoreBadge> For(LibraryEntry e, RlApp project)
        {
            var badges = new List<ScoreBadge>();
            var players = PlayerScore.Parse(e?.Title?.Why);
            if (players != null)
                badges.Add(new ScoreBadge
                {
                    Score = players + "%", Label = "Positive", Source = Constants.FullListSourceName,
                    Tooltip = "Player rating from RecompLauncher"
                });

            var h = project?.Haven;
            if (h?.Grade != null)
            {
                var stage = (h.Stage ?? "").Trim();
                badges.Add(new ScoreBadge
                {
                    Score = h.Quality.Trim().ToUpperInvariant(), Label = h.Grade, Source = Constants.HavenSourceName,
                    Grade = h.Quality.Trim().ToUpperInvariant(), Url = h.PageUrl,
                    Tooltip = "Graded by RecompHaven" + (stage.Length == 0 ? "" : " · " + char.ToUpperInvariant(stage[0]) + stage.Substring(1))
                        + (h.Ai ? " · Flags AI-generated code" : "")
                });
            }
            return badges;
        }

        // the game's rating on IGDB, out of 100; null when the catalog has none
        public static ScoreBadge Igdb(RlAbout about)
        {
            if (!(about?.Rating > 0)) return null;
            return new ScoreBadge
            {
                Score = Math.Round(about.Rating.Value).ToString(CultureInfo.InvariantCulture), Label = "Rating", Source = "IGDB",
                Tooltip = "The game's rating on IGDB, out of 100", Url = SafeUrl.Https(about.Url, "igdb.com")
            };
        }
    }
}

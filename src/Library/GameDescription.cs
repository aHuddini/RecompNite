using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using RecompNite.Catalog;

namespace RecompNite.Library
{
    // What RecompNite says about a game, in the Recomps panel and in Playnite's game view: the game itself (the
    // catalog's IGDB data), then the port. A field the catalog leaves out is null, never empty.
    public class GameDescription
    {
        // Tuning: a port's feature list is a few highlights, not its changelog
        private const int MaxFeatures = 8;

        public string Summary { get; private set; }
        // release year, developer, genres and series, as one line
        public string Facts { get; private set; }
        // the same and more, labelled, for the panel's tiles
        public IReadOnlyList<Fact> Tiles { get; private set; }
        public ScoreBadge Rating { get; private set; }
        public string Blurb { get; private set; }
        public IReadOnlyList<string> Features { get; private set; }
        public string Needs { get; private set; }
        public bool HasAbout => Summary != null || Tiles.Count > 0 || Rating != null;
        // the game on IGDB, for its screenshots; null when the catalog has no id
        public long? Igdb { get; private set; }

        public static GameDescription For(LibraryEntry e, RlApp project)
        {
            var about = e.SubGame?.About ?? project.About;
            var year = DateTime.TryParse(about?.Released, CultureInfo.InvariantCulture, DateTimeStyles.None, out var released)
                ? released.Year.ToString(CultureInfo.InvariantCulture) : null;
            var genres = Clean(about?.Genres);
            var facts = new[] { year, Text(about?.Developer), genres.Count == 0 ? null : string.Join(", ", genres), Text(about?.Series) }
                .Where(f => f != null).ToList();
            var features = Clean(project.Features).Take(MaxFeatures).ToList();
            var modes = Clean(about?.Modes);
            var tiles = new List<Fact>();
            void Tile(string label, string value) { if (value != null) tiles.Add(new Fact { Label = label, Value = value }); }
            Tile("Released", year);
            Tile("Developer", Text(about?.Developer));
            Tile("Publisher", Text(about?.Publisher));
            Tile("Genres", genres.Count == 0 ? null : string.Join(", ", genres));
            Tile("Series", Text(about?.Series));
            Tile("Modes", modes.Count == 0 ? null : string.Join(", ", modes));
            return new GameDescription
            {
                Summary = Text(about?.Summary),
                Facts = facts.Count == 0 ? null : string.Join(" · ", facts),
                Tiles = tiles,
                Rating = ScoreBadges.Igdb(about),
                Blurb = Text(project.Blurb),
                Features = features.Count == 0 ? null : features,
                Needs = Text(project.Needs) ?? Text(project.Boot?.Files?.What),
                Igdb = about?.Igdb > 0 ? about.Igdb : null
            };
        }

        private static string Text(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

        private static List<string> Clean(IEnumerable<string> items) =>
            (items ?? Enumerable.Empty<string>()).Select(Text).Where(t => t != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using Playnite.SDK.Models;
using RecompNite.Catalog;
using RecompNite.Common;
using RecompNite.Install;

namespace RecompNite.Library
{
    public static class GameMetadataMapper
    {
        private const string RecompLauncherSite = "https://recomplauncher.com";

        public static GameMetadata Map(LibraryEntry e, RlApp project, InstallRecord installed, Func<string, bool> fileExists = null)
        {
            var about = e.SubGame?.About ?? project.About;
            var multiplayer = MultiplayerClassifier.Classify(project, e.Curated);
            var ai = AiUsageFormatter.Describe(project, e.Curated);
            // installed only while the recorded program is still there; fileExists is File.Exists unless a test says otherwise
            var exists = fileExists ?? System.IO.File.Exists;
            var isInstalled = installed?.Folder != null && installed.Program != null && exists(System.IO.Path.Combine(installed.Folder, installed.Program));

            var meta = new GameMetadata
            {
                GameId = e.GameId,
                Name = e.Name,
                Source = new MetadataNameProperty(e.CommunityOnly ? Constants.CommunitySourceName : e.IsCurated ? Constants.CuratedSourceName : Constants.FullListSourceName),
                IsInstalled = isInstalled,
                InstallDirectory = isInstalled ? installed.Folder : null,
                Icon = File(IconUrl(e, project)),
                CoverImage = File(CoverUrl(e, project)),
                BackgroundImage = File(HeroUrl(e, project)),
                CommunityScore = PlayerScore.Parse(e.Title?.Why),
                Links = Links(project, about),
                Features = new HashSet<MetadataProperty>(),
                Tags = new HashSet<MetadataProperty>(),
                Description = Description(e, project, multiplayer, ai)
            };

            var spec = PlatformMap.ToSpecId(e.Origin);
            if (spec != null) meta.Platforms = new HashSet<MetadataProperty> { new MetadataSpecProperty(spec) };

            if (multiplayer == Multiplayer.Online || multiplayer == Multiplayer.Both) meta.Features.Add(new MetadataNameProperty("Online Multiplayer"));
            if (multiplayer == Multiplayer.Local || multiplayer == Multiplayer.Both) meta.Features.Add(new MetadataNameProperty("Local Multiplayer"));

            foreach (var tag in AiTags(ai)) meta.Tags.Add(new MetadataNameProperty(tag));
            if (!string.IsNullOrWhiteSpace(e.Curated?.Rating)) meta.Tags.Add(new MetadataNameProperty("RecompNite: " + e.Curated.Rating.Trim()));

            if (DateTime.TryParse(about?.Released, CultureInfo.InvariantCulture, DateTimeStyles.None, out var released))
                meta.ReleaseDate = new ReleaseDate(released);

            return meta;
        }

        // a game of a port that lists several has its own pictures
        public static string IconUrl(LibraryEntry e, RlApp project) => e.SubGame?.Icon ?? project.Icon;

        public static string CoverUrl(LibraryEntry e, RlApp project) => e.SubGame?.Cover ?? project.Cover;

        public static string HeroUrl(LibraryEntry e, RlApp project) => e.SubGame?.Hero ?? project.Hero;

        private static MetadataFile File(string url)
        {
            var safe = SafeUrl.Https(url);
            return safe == null ? null : new MetadataFile(safe);
        }

        private static List<Link> Links(RlApp project, RlAbout about)
        {
            var links = new List<Link>();
            var repo = SafeUrl.GitHubRepo(project.Repo);
            if (repo != null) links.Add(new Link("Project", repo));
            links.Add(new Link("RecompLauncher", RecompLauncherSite));
            var igdb = SafeUrl.Https(about?.Url, "igdb.com");
            if (igdb != null) links.Add(new Link("IGDB", igdb));
            return links;
        }

        private static IEnumerable<string> AiTags(AiUsage ai)
        {
            if (ai.Source == AiSource.NotStated) return new[] { "AI: not stated" };
            return ai.Uses.Count == 0 ? new[] { "No AI" } : ai.Uses.Select(u => "AI: " + u);
        }

        private static string Description(LibraryEntry e, RlApp project, Multiplayer multiplayer, AiUsage ai)
        {
            var html = new StringBuilder();
            void Paragraph(string text)
            {
                if (!string.IsNullOrWhiteSpace(text)) html.Append("<p>").Append(Enc(text)).Append("</p>");
            }
            void Section(string heading, string text)
            {
                if (string.IsNullOrWhiteSpace(text)) return;
                html.Append("<h3>").Append(heading).Append("</h3>");
                Paragraph(text);
            }

            // the game first, then the port; every catalog string is encoded
            var d = GameDescription.For(e, project);
            if (d.HasAbout)
            {
                html.Append("<h2>About the game</h2>");
                Paragraph(d.Summary);
                Paragraph(d.Facts);
            }
            html.Append("<h2>This port</h2>");
            Paragraph(d.Blurb);
            if (d.Features != null)
                html.Append("<ul>").Append(string.Concat(d.Features.Select(f => "<li>" + Enc(f) + "</li>"))).Append("</ul>");
            Section("What you need", d.Needs);
            Section("First run", project.Boot?.PlayerNote);
            Section("AI use", ai.Sentence);
            var mp = PillBuilder.MultiplayerText(multiplayer);
            Section("Multiplayer", multiplayer == Multiplayer.None ? "None" : mp == null ? "Not stated" : mp == "Multiplayer" ? "Multiplayer (type not stated)" : mp);

            var rating = string.IsNullOrWhiteSpace(e.Curated?.Rating) ? null : "RecompNite rating: " + e.Curated.Rating.Trim();
            var evidence = string.IsNullOrWhiteSpace(e.Title?.Why) ? null : "RecompLauncher: " + e.Title.Why.Trim();
            Section("Rating", rating);
            if (rating == null) Section("Rating", evidence);
            else Paragraph(evidence);
            if (!string.IsNullOrWhiteSpace(e.Curated?.Note)) Paragraph("RecompNite's note: " + e.Curated.Note);
            if (!e.IsCurated && !e.CommunityOnly) html.Append("<p><i>").Append(Enc(Constants.Attribution)).Append("</i></p>");
            return html.ToString();
        }

        private static string Enc(string text)
        {
            return WebUtility.HtmlEncode(text.Trim());
        }
    }
}

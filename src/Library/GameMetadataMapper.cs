using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
                Links = Links(e, project, about),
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

        // the game's page on RecompLauncher's site, a collection's games each having one; null for a port it does not list
        public static string LauncherPage(LibraryEntry e, RlApp project)
        {
            if (project.Community) return null;
            var game = !string.IsNullOrEmpty(e.SubGame?.Id) && project.Games?.Contains(e.SubGame) == true ? "--" + e.SubGame.Id : "";
            return Constants.RecompLauncherSite + "/game/" + Uri.EscapeDataString(project.Id + game);
        }

        // Up to 0.4.0-beta3 the RecompLauncher link was the site's home page and a GitLab port's Project link led to that
        // name on GitHub, and Playnite keeps a game's links once it is imported. The links with those corrected, or null
        // when there is nothing to correct; the player's own stay.
        public static List<Link> CorrectedLinks(IEnumerable<Link> links, LibraryEntry e, RlApp project)
        {
            var repo = RepoAddress.Parse(project.Repo);
            bool Home(Link l) => l.Name == LauncherLinkName && l.Url?.TrimEnd('/') == Constants.RecompLauncherSite;
            bool WrongHost(Link l) => l.Name == ProjectLinkName && repo?.Host == RepoHost.GitLab && l.Url == SafeUrl.GitHubRepo(repo.Path);
            if (links?.Any(l => Home(l) || WrongHost(l)) != true) return null;
            var page = LauncherPage(e, project);
            return links.Where(l => page != null || !Home(l))
                .Select(l => Home(l) ? new Link(l.Name, page) : WrongHost(l) ? new Link(l.Name, repo.PageUrl) : l).ToList();
        }

        // The details that need no Playnite database, over a library game's own. What the catalog does not state stays, as
        // do links of other names; score, favorite, notes and play time are the player's and are never touched.
        public static void CopyText(GameMetadata details, Game game)
        {
            game.Name = details.Name;
            game.Description = details.Description;
            game.ReleaseDate = details.ReleaseDate ?? game.ReleaseDate;
            game.CommunityScore = details.CommunityScore ?? game.CommunityScore;
            var own = (game.Links ?? new ObservableCollection<Link>()).Where(l => !details.Links.Any(d => d.Name == l.Name));
            game.Links = new ObservableCollection<Link>(details.Links.Concat(own));
        }

        private const string LauncherLinkName = "RecompLauncher";
        private const string ProjectLinkName = "Project";

        private static List<Link> Links(LibraryEntry e, RlApp project, RlAbout about)
        {
            var links = new List<Link>();
            var repo = RepoAddress.Parse(project.Repo)?.PageUrl;
            if (repo != null) links.Add(new Link(ProjectLinkName, repo));
            var page = LauncherPage(e, project);
            if (page != null) links.Add(new Link(LauncherLinkName, page));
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

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace RecompNite.Library
{
    // Screenshots for the Recomps panel, from a port's GitHub README: the catalog has none. The README is remote and
    // untrusted, so only https pictures come out, and the badges and buttons READMEs are full of are left out.
    public static class ReadmeImages
    {
        // Tuning: a strip the player can scroll in one or two flicks
        public const int MaxImages = 8;
        // the longest real README in the catalog is well under this; a bigger one is cut, not parsed whole
        private const int MaxReadmeChars = 512 * 1024;
        private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);

        // a README is written by whoever owns the repo: its pictures are fetched only from GitHub, so a link in it
        // can't reach the player's network or tell another server they opened the panel
        private static readonly string[] ScreenshotHosts = { "github.com", "githubusercontent.com" };

        private static readonly Regex MarkdownImage = new Regex(@"!\[[^\]]*\]\(\s*<?([^\s)>]+)>?(?:\s+(?:""[^""]*""|'[^']*'))?\s*\)",
            RegexOptions.CultureInvariant, MatchTimeout);
        private static readonly Regex HtmlImage = new Regex(@"<img\b[^>]*?\bsrc\s*=\s*([""'])(.*?)\1",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline, MatchTimeout);

        // hosts that serve badges, buttons and widgets rather than pictures of the game
        private static readonly string[] BadgeHosts =
        {
            "shields.io", "badgen.net", "badge.fury.io", "travis-ci.org", "travis-ci.com", "ci.appveyor.com", "codecov.io",
            "coveralls.io", "sonarcloud.io", "codacy.com", "discordapp.com", "discord.com", "ko-fi.com", "buymeacoffee.com",
            "liberapay.com", "patreon.com", "netlify.com", "deepwiki.com", "vercel.app", "star-history.com", "starchart.cc",
            "contrib.rocks", "repobeats.axiom.co", "visitor-badge.laobi.icu", "komarev.com"
        };

        // where the README may be, in the order to try; null for a repo that is not owner/name
        public static IReadOnlyList<string> ReadmeUrls(string repo)
        {
            if (SafeUrl.GitHubRepo(repo) == null) return null;
            var root = RawRoot(repo);
            return new[] { root + "README.md", root + "readme.md", root + "Readme.md" };
        }

        // the README's pictures in the order they appear: https on GitHub only, relative paths resolved in the repo,
        // badges out. Nothing for a README that takes too long to read.
        public static IReadOnlyList<string> Extract(string markdown, string repo)
        {
            if (string.IsNullOrEmpty(markdown) || SafeUrl.GitHubRepo(repo) == null) return new string[0];
            if (markdown.Length > MaxReadmeChars) markdown = markdown.Substring(0, MaxReadmeChars);
            try { return Pictures(markdown, new Uri(RawRoot(repo))); }
            catch (RegexMatchTimeoutException) { return new string[0]; }
        }

        private static IReadOnlyList<string> Pictures(string markdown, Uri root)
        {
            return MarkdownImage.Matches(markdown).Cast<Match>().Select(m => (m.Index, Src: m.Groups[1].Value))
                .Concat(HtmlImage.Matches(markdown).Cast<Match>().Select(m => (m.Index, Src: m.Groups[2].Value)))
                .OrderBy(m => m.Index)
                .Select(m => Resolve(m.Src, root))
                .Where(u => u != null && !IsBadge(u))
                .Distinct()
                .Take(MaxImages)
                .ToList();
        }

        private static string RawRoot(string repo) => "https://raw.githubusercontent.com/" + repo.Trim() + "/HEAD/";

        private static string Resolve(string src, Uri root)
        {
            src = System.Net.WebUtility.HtmlDecode(src ?? "").Trim();
            if (src.Length == 0 || src.StartsWith("#") || src.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return null;
            if (src.StartsWith("//")) src = "https:" + src;
            // "/docs/a.png" in a README means the repo's root, not the host's
            else if (src.StartsWith("/")) src = src.TrimStart('/');
            if (!Uri.TryCreate(root, src, out var uri)) return null;
            var url = SafeUrl.Https(uri.AbsoluteUri, ScreenshotHosts);
            if (url == null) return null;
            // a picture linked as a page on github.com is served from its raw address
            var u = new Uri(url);
            if (u.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) && u.AbsolutePath.Contains("/blob/"))
                url = "https://github.com" + ReplaceFirst(u.AbsolutePath, "/blob/", "/raw/") + u.Query;
            return url;
        }

        private static string ReplaceFirst(string s, string find, string with)
        {
            var at = s.IndexOf(find, StringComparison.Ordinal);
            return s.Substring(0, at) + with + s.Substring(at + find.Length);
        }

        private static bool IsBadge(string url)
        {
            var u = new Uri(url);
            var host = u.Host.ToLowerInvariant();
            var path = u.AbsolutePath.ToLowerInvariant();
            return BadgeHosts.Any(h => host == h || host.EndsWith("." + h))
                || path.EndsWith(".svg")
                || path.Contains("/badge") || path.Contains("badge.")
                // a workflow's status picture
                || (host == "github.com" && path.Contains("/actions/workflows/"));
        }
    }
}

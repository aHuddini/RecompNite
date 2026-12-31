using System;
using System.Linq;
using System.Text.RegularExpressions;
using RecompNite.Common;
using RecompNite.Library;

namespace RecompNite.Catalog
{
    public enum RepoHost { GitHub, GitLab, Forgejo }

    // Where a port's repository lives. A repo off GitHub carries its host ("gitlab:group/name",
    // "forgejo:server/owner/name"), so code that only knows GitHub finds no owner/name in it and leaves it alone.
    public sealed class RepoAddress
    {
        private const string GitLabServer = "gitlab.com";

        // a DNS name with a dot; an IP address or a port does not fit
        private static readonly Regex Server = new Regex(@"^(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+[a-z](?:[a-z0-9-]*[a-z0-9])\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // endings that name machines on the player's own network
        private static readonly string[] LocalEndings = { ".local", ".localhost", ".localdomain", ".lan", ".internal", ".intranet", ".home", ".corp", ".home.arpa" };
        private static readonly Regex Segment = new Regex(@"^[A-Za-z0-9_.-]+\z", RegexOptions.CultureInvariant);

        public RepoHost Host { get; private set; }
        // "owner/name"; GitLab may have groups inside groups
        public string Path { get; private set; }
        public string PageUrl { get; private set; }
        public string HostName { get; private set; }
        public string ReleasesUrl { get; private set; }

        // the catalog names a repo's host apart from the repo, and names none for GitHub
        public static string Qualify(string host, string repo) =>
            string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(repo) || Is(host, "github") ? repo : host.Trim().ToLowerInvariant() + ":" + repo.Trim();

        // null when the host is unknown or any part of the address is not plain: the text is remote and goes into URLs
        public static RepoAddress Parse(string repo)
        {
            var text = repo?.Trim() ?? "";
            var colon = text.IndexOf(':');
            if (colon < 0)
            {
                var page = SafeUrl.GitHubRepo(text);
                return page == null ? null : new RepoAddress
                {
                    Host = RepoHost.GitHub, Path = text, PageUrl = page, HostName = "GitHub",
                    ReleasesUrl = Constants.GitHubApiBase + "/repos/" + text + "/releases?per_page=30"
                };
            }

            var host = text.Substring(0, colon);
            var parts = text.Substring(colon + 1).Split('/');
            if (parts.Length < 2 || parts.Any(p => !Segment.IsMatch(p) || p.Trim('.').Length == 0)) return null;
            if (Is(host, "gitlab"))
            {
                var path = string.Join("/", parts);
                return new RepoAddress
                {
                    Host = RepoHost.GitLab, Path = path, PageUrl = "https://" + GitLabServer + "/" + path, HostName = "GitLab",
                    ReleasesUrl = "https://" + GitLabServer + "/api/v4/projects/" + Uri.EscapeDataString(path) + "/releases?per_page=100"
                };
            }
            if (Is(host, "forgejo") && parts.Length == 3 && Server.IsMatch(parts[0])
                && !LocalEndings.Any(e => parts[0].EndsWith(e, StringComparison.OrdinalIgnoreCase)))
            {
                var path = parts[1] + "/" + parts[2];
                return new RepoAddress
                {
                    Host = RepoHost.Forgejo, Path = path, PageUrl = "https://" + parts[0] + "/" + path, HostName = parts[0],
                    ReleasesUrl = "https://" + parts[0] + "/api/v1/repos/" + path + "/releases?limit=50"
                };
            }
            return null;
        }

        private static bool Is(string a, string b) => string.Equals(a.Trim(), b, StringComparison.OrdinalIgnoreCase);
    }
}

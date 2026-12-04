using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace RecompNite.Library
{
    // catalog text is remote and untrusted: only plain https links and images get through
    public static class SafeUrl
    {
        private static readonly Regex Repo = new Regex(@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$", RegexOptions.CultureInvariant);

        // allowedHosts empty: any host; otherwise the host must be one of them or a subdomain of one
        public static string Https(string url, params string[] allowedHosts)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return null;
            if (allowedHosts.Length == 0) return u.AbsoluteUri;
            var host = u.Host.ToLowerInvariant();
            return allowedHosts.Any(h => host == h || host.EndsWith("." + h)) ? u.AbsoluteUri : null;
        }

        public static string GitHubRepo(string repo)
        {
            return repo != null && Repo.IsMatch(repo.Trim()) ? "https://github.com/" + repo.Trim() : null;
        }
    }
}

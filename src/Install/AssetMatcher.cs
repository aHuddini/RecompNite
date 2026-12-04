using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RecompNite.Net;

namespace RecompNite.Install
{
    public static class AssetMatcher
    {
        // only * is a wildcard (any run of characters); the whole name must match, ignoring case
        public static GhAsset Match(string glob, IEnumerable<GhAsset> assets)
        {
            if (glob == null || assets == null) return null;
            var pattern = "^" + string.Join(".*", glob.Split('*').Select(Regex.Escape)) + "$";
            var re = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);
            return assets.FirstOrDefault(a => a?.Name != null && re.IsMatch(a.Name));
        }
    }
}

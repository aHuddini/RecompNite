using System.Collections.Generic;
using System.Linq;
using RecompNite.Net;

namespace RecompNite.Install
{
    public static class AssetMatcher
    {
        public static GhAsset Match(string glob, IEnumerable<GhAsset> assets)
        {
            if (glob == null || assets == null) return null;
            return assets.FirstOrDefault(a => a?.Name != null && IsMatch(glob, a.Name));
        }

        // only * is special (any run of characters); the whole name must match, ignoring case.
        // Linear two-pointer match, not a regex: the glob is remote text and a regex with many * can backtrack for ages.
        private static bool IsMatch(string glob, string name)
        {
            int g = 0, n = 0, star = -1, resume = 0;
            while (n < name.Length)
            {
                if (g < glob.Length && glob[g] == '*') { star = g++; resume = n; }
                else if (g < glob.Length && char.ToUpperInvariant(glob[g]) == char.ToUpperInvariant(name[n])) { g++; n++; }
                else if (star >= 0) { g = star + 1; n = ++resume; }
                else return false;
            }
            while (g < glob.Length && glob[g] == '*') g++;
            return g == glob.Length;
        }
    }
}

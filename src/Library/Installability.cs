using System;
using System.Linq;
using RecompNite.Catalog;

namespace RecompNite.Library
{
    public static class Installability
    {
        private static readonly string[] Extensions = { ".tar.gz", ".tar.xz", ".zip", ".7z", ".rar", ".exe", ".msi" };

        public static bool IsInstallable(RlApp a)
        {
            string asset;
            if (a == null || a.Soon) return false;
            if (a.Systems == null || !a.Systems.Contains("windows", StringComparer.OrdinalIgnoreCase)) return false;
            if ((asset = Windows(a.Assets)) == null) return false;
            var kind = a.Boot?.Kind;
            if (Is(kind, "not-a-game") || Is(kind, "source")) return false;
            return ExtensionOf(asset) != null;
        }

        internal static bool Is(string value, string expected)
        {
            return string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
        }

        // the catalog keys per-system maps by lower-case name today; do not rely on it
        internal static T Windows<T>(System.Collections.Generic.Dictionary<string, T> map) where T : class
        {
            return map?.FirstOrDefault(p => Is(p.Key, "windows")).Value;
        }

        // the asset name may be a glob such as Game-*-Windows.zip, so only the ending counts
        internal static string ExtensionOf(string assetName)
        {
            return Extensions.FirstOrDefault(e => assetName != null && assetName.EndsWith(e, StringComparison.OrdinalIgnoreCase));
        }
    }
}

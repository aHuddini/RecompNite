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
            if (a == null || a.Soon) return false;
            if (a.Systems == null || !a.Systems.Contains("windows")) return false;
            if (a.Assets == null || !a.Assets.TryGetValue("windows", out var asset)) return false;
            var kind = a.Boot?.Kind;
            if (kind == "not-a-game" || kind == "source") return false;
            return ExtensionOf(asset) != null;
        }

        // the asset name may be a glob such as Game-*-Windows.zip, so only the ending counts
        internal static string ExtensionOf(string assetName)
        {
            return Extensions.FirstOrDefault(e => assetName != null && assetName.EndsWith(e, StringComparison.OrdinalIgnoreCase));
        }
    }
}

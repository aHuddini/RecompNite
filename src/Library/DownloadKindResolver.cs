using RecompNite.Catalog;

namespace RecompNite.Library
{
    public enum DownloadKind { Archive, SingleProgram, Installer, Unsupported }

    public static class DownloadKindResolver
    {
        public static DownloadKind Resolve(RlApp a, string assetName, string curatedKind)
        {
            switch ((curatedKind ?? "").Trim().ToLowerInvariant())
            {
                case "installer": return DownloadKind.Installer;
                case "archive": return DownloadKind.Archive;
                case "single-exe": return DownloadKind.SingleProgram;
            }

            switch (Installability.ExtensionOf(assetName))
            {
                case null: return DownloadKind.Unsupported;
                case ".msi": return DownloadKind.Installer;
                case ".exe":
                    return a != null && (Installability.Is(a.Boot?.Kind, "installer") || a.Installer)
                        ? DownloadKind.Installer
                        : DownloadKind.SingleProgram;
                default: return DownloadKind.Archive;
            }
        }
    }
}

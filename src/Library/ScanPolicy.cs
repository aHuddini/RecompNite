using RecompNite.Catalog;

namespace RecompNite.Library
{
    public enum ScanVerdict { Clear, Warn, Block }

    public static class ScanPolicy
    {
        // a suggested port that neither RecompLauncher nor RecompHaven lists: nobody but its makers has looked at it
        public static bool Unvetted(RlApp a) => a?.Community == true && a.Haven == null;

        // Off GitHub a port is installed only as RecompLauncher scanned it: that very version, its checksum matching.
        public static bool OnlyScannedVersion(RlApp a) => RepoAddress.Parse(a?.Repo) is RepoAddress address && address.Host != RepoHost.GitHub;

        public static ScanVerdict Evaluate(RlApp a)
        {
            var file = Installability.Windows(a?.Files);
            if (file == null) return ScanVerdict.Warn;

            switch ((file.Scan ?? "").ToLowerInvariant())
            {
                case "green": return ScanVerdict.Clear;
                case "red": return ScanVerdict.Block;
                default: return ScanVerdict.Warn;
            }
        }
    }
}

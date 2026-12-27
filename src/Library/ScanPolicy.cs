using RecompNite.Catalog;

namespace RecompNite.Library
{
    public enum ScanVerdict { Clear, Warn, Block }

    public static class ScanPolicy
    {
        // a suggested port that neither RecompLauncher nor RecompHaven lists: nobody but its makers has looked at it
        public static bool Unvetted(RlApp a) => a?.Community == true && a.Haven == null;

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

using RecompNite.Catalog;

namespace RecompNite.Library
{
    public enum ScanVerdict { Clear, Warn, Block }

    public static class ScanPolicy
    {
        public static ScanVerdict Evaluate(RlApp a)
        {
            RlFile file = null;
            if (a?.Files == null || !a.Files.TryGetValue("windows", out file) || file == null)
                return ScanVerdict.Warn;

            switch ((file.Scan ?? "").ToLowerInvariant())
            {
                case "green": return ScanVerdict.Clear;
                case "red": return ScanVerdict.Block;
                default: return ScanVerdict.Warn;
            }
        }
    }
}

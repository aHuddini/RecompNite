using System.Text.RegularExpressions;

namespace RecompNite.Library
{
    public static class PlayerScore
    {
        private static readonly Regex Percent = new Regex(@"(\d{1,3})%\s+from players", RegexOptions.IgnoreCase);

        public static int? Parse(string why)
        {
            var m = Percent.Match(why ?? "");
            return m.Success ? int.Parse(m.Groups[1].Value) : (int?)null;
        }
    }
}

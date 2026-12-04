using System.Linq;

namespace RecompNite.Library
{
    public static class GameNameKey
    {
        public static string Normalize(string game)
        {
            return new string((game ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        }
    }
}

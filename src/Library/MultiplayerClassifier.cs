using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RecompNite.Catalog;
using RecompNite.Curated;

namespace RecompNite.Library
{
    public enum Multiplayer { NotStated, None, Online, Local, Both, Unspecified }

    public static class MultiplayerClassifier
    {
        private const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        private static readonly Regex OnlineWords = new Regex(@"\b(online|netplay|net play)\b", Opts);
        private static readonly Regex LocalWords = new Regex(@"\b(local|couch|split[- ]?screen)\b", Opts);
        private static readonly Regex GenericWords = new Regex(@"\b(multi-?player|co-?op)\b", Opts);

        public static Multiplayer Classify(RlApp a, CuratedEntry c)
        {
            var fromCurated = FromTexts(new[] { c?.Multiplayer });
            if (fromCurated != Multiplayer.NotStated) return fromCurated;

            var fromBoot = FromTexts(new[] { a?.Boot?.Multiplayer });
            if (fromBoot != Multiplayer.NotStated) return fromBoot;

            return FromTexts(a?.Tags ?? new List<string>());
        }

        // each tag is read on its own, whole words only, so "Localization" is not "local"
        private static Multiplayer FromTexts(IEnumerable<string> texts)
        {
            bool online = false, local = false, generic = false;
            foreach (var text in texts.Where(t => !string.IsNullOrWhiteSpace(t)))
            {
                var t = text.Trim();
                if (t.Equals("none", System.StringComparison.OrdinalIgnoreCase)) return Multiplayer.None;
                if (t.Equals("both", System.StringComparison.OrdinalIgnoreCase)) return Multiplayer.Both;
                online |= OnlineWords.IsMatch(t);
                local |= LocalWords.IsMatch(t);
                generic |= GenericWords.IsMatch(t);
            }

            if (online && local) return Multiplayer.Both;
            if (online) return Multiplayer.Online;
            if (local) return Multiplayer.Local;
            return generic ? Multiplayer.Unspecified : Multiplayer.NotStated;
        }
    }
}

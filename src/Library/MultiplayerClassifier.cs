using System;
using System.Linq;
using RecompNite.Catalog;
using RecompNite.Curated;

namespace RecompNite.Library
{
    public enum Multiplayer { NotStated, None, Online, Local, Both, Unspecified }

    public static class MultiplayerClassifier
    {
        private static readonly string[] OnlineWords = { "online", "netplay", "net play" };
        private static readonly string[] LocalWords = { "local", "split", "couch" };

        public static Multiplayer Classify(RlApp a, CuratedEntry c)
        {
            var fromCurated = FromText(c?.Multiplayer);
            if (fromCurated != Multiplayer.NotStated) return fromCurated;

            var fromBoot = FromText(a?.Boot?.Multiplayer);
            if (fromBoot != Multiplayer.NotStated) return fromBoot;

            var tags = a?.Tags ?? new System.Collections.Generic.List<string>();
            return FromText(string.Join(" ", tags));
        }

        // free text from a tag list or a stated value; anything that only says "multiplayer" stays unspecified
        private static Multiplayer FromText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Multiplayer.NotStated;
            var t = text.ToLowerInvariant();
            if (t.Trim() == "none") return Multiplayer.None;
            if (t.Trim() == "both") return Multiplayer.Both;

            var online = OnlineWords.Any(t.Contains);
            var local = LocalWords.Any(t.Contains);
            if (online && local) return Multiplayer.Both;
            if (online) return Multiplayer.Online;
            if (local) return Multiplayer.Local;
            return t.Contains("multi") || t.Contains("co-op") || t.Contains("coop") ? Multiplayer.Unspecified : Multiplayer.NotStated;
        }
    }
}

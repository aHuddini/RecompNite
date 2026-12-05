using System.Collections.Generic;
using System.Linq;

namespace RecompNite.Library
{
    // decides what happens to games already in the Playnite library; knows nothing of Playnite
    public static class LibrarySync
    {
        // current: ids the settings produce now; full: ids the full list would produce; kept: games the player added
        // themselves, which stay whatever the settings say
        public static (IReadOnlyList<string> Remove, IReadOnlyList<string> MarkDelisted, IReadOnlyList<string> Unmark) Plan(
            IEnumerable<(string GameId, bool IsInstalled, bool HasDelistedTag)> existing, ISet<string> current, ISet<string> full,
            ISet<string> kept = null)
        {
            var list = existing.ToList();
            // the full list is off: the game is still listed, just not wanted here
            var remove = list.Where(g => !g.IsInstalled && full.Contains(g.GameId) && !current.Contains(g.GameId)
                && (kept == null || !kept.Contains(g.GameId))).Select(g => g.GameId).ToList();
            var delisted = list.Where(g => !current.Contains(g.GameId) && !full.Contains(g.GameId));
            // a game that is about to be removed has no tag left to take off
            return (remove,
                delisted.Where(g => !g.HasDelistedTag).Select(g => g.GameId).ToList(),
                list.Where(g => g.HasDelistedTag && (current.Contains(g.GameId) || full.Contains(g.GameId)) && !remove.Contains(g.GameId)).Select(g => g.GameId).ToList());
        }

        // the ids the settings produce that the library lacks, in catalog order; excluded: the games the player told Playnite never to import
        public static IReadOnlyList<string> Missing(IEnumerable<string> current, ISet<string> existing, ISet<string> excluded)
        {
            return current.Where(id => !existing.Contains(id) && !excluded.Contains(id)).Distinct().ToList();
        }
    }
}

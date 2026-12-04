using System.Collections.Generic;
using System.Linq;

namespace RecompNite.Library
{
    // decides what happens to games already in the Playnite library; knows nothing of Playnite
    public static class LibrarySync
    {
        // current: ids the settings produce now; full: ids the full list would produce
        public static (IReadOnlyList<string> Remove, IReadOnlyList<string> MarkDelisted, IReadOnlyList<string> Unmark) Plan(
            IEnumerable<(string GameId, bool IsInstalled, bool HasDelistedTag)> existing, ISet<string> current, ISet<string> full)
        {
            var list = existing.ToList();
            // the full list is off: the game is still listed, just not wanted here
            var remove = list.Where(g => !g.IsInstalled && full.Contains(g.GameId) && !current.Contains(g.GameId)).Select(g => g.GameId).ToList();
            var delisted = list.Where(g => !current.Contains(g.GameId) && !full.Contains(g.GameId));
            // a game that is about to be removed has no tag left to take off
            return (remove,
                delisted.Where(g => !g.HasDelistedTag).Select(g => g.GameId).ToList(),
                list.Where(g => g.HasDelistedTag && (current.Contains(g.GameId) || full.Contains(g.GameId)) && !remove.Contains(g.GameId)).Select(g => g.GameId).ToList());
        }
    }
}

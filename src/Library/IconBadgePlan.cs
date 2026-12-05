using System;
using System.Collections.Generic;
using System.Linq;

namespace RecompNite.Library
{
    // which RecompNite games still need the "R" block on their icon. Each game is badged once, so an icon the player
    // changes afterwards stays theirs.
    public static class IconBadgePlan
    {
        // games: Playnite id with the catalog's icon and cover links. Sources: the images to try in order; empty means a plain tile.
        public static IReadOnlyList<(Guid Id, IReadOnlyList<string> Sources)> Plan(
            IEnumerable<(Guid Id, string Icon, string Cover)> games, ICollection<Guid> badged)
        {
            return games
                .Where(g => !badged.Contains(g.Id))
                .Select(g => (g.Id, (IReadOnlyList<string>)new[] { SafeUrl.Https(g.Icon), SafeUrl.Https(g.Cover) }
                    .Where(u => u != null).Distinct().ToList()))
                .ToList();
        }
    }
}

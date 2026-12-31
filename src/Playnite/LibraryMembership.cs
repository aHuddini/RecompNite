using System;
using RecompNite.Install;
using RecompNite.Library;

namespace RecompNite.Playnite
{
    // The Recomps view's library toggle. A game taken out goes on Playnite's import exclusions, the list every sync
    // honours (Playnite's own and RecompNite's), so no sync brings it back; added again, it comes off that list and is
    // kept whatever the full-list setting says.
    public class LibraryMembership
    {
        private readonly InstallStore _installs;

        // the Playnite side: the library game of a catalog game id, if any; import; delete; exclude; include
        public Func<string, Guid?> Find { get; set; }
        public Func<LibraryEntry, Guid> Import { get; set; }
        public Action<Guid> Delete { get; set; }
        public Action<LibraryEntry> Exclude { get; set; }
        public Action<string> Include { get; set; }
        public Func<string, bool> IsExcluded { get; set; }
        // Playnite's own Favorite and UserScore (0 to 100, null for none) on a library game
        public Action<Guid, bool> SetFavorite { get; set; }
        public Action<Guid, int?> SetScore { get; set; }

        public LibraryMembership(InstallStore installs) => _installs = installs;

        // A favorite or a score lives on the library game, so a game not in the library is added first, exactly as Add
        // to library does. True when it was added.
        public bool Favorite(LibraryEntry entry, bool on) => Set(entry, id => SetFavorite(id, on));

        public bool Score(LibraryEntry entry, int? score) => Set(entry, id => SetScore(id, score));

        private bool Set(LibraryEntry entry, Action<Guid> set)
        {
            var id = Find(entry.GameId);
            set(id ?? Add(entry));
            return id == null;
        }

        public Guid Add(LibraryEntry entry)
        {
            Include(entry.GameId);
            _installs.Keep(entry.GameId);
            return Find(entry.GameId) ?? Import(entry);
        }

        // Adds a game not in the library so Playnite can install it. Undo, for an install that came to nothing, leaves
        // things as they were: a game the player had taken out goes back on the import exclusions, so no sync adds it.
        public (Guid Id, Action Undo) AddForInstall(LibraryEntry entry)
        {
            // a sync may have added it a moment ago; then it is not this install's to take out
            var there = Find(entry.GameId);
            if (there != null) return (there.Value, () => { });
            var excluded = IsExcluded(entry.GameId);
            var kept = _installs.Kept().Contains(entry.GameId);
            var id = Add(entry);
            return (id, () =>
            {
                if (excluded) Exclude(entry);
                if (!kept) _installs.Unkeep(entry.GameId);
                Delete(id);
            });
        }

        // the caller makes sure the game is not installed
        public void Remove(LibraryEntry entry)
        {
            var id = Find(entry.GameId);
            if (id == null) return;
            // excluded first: should the delete then fail the game just stays; the other way round, a failed exclusion
            // would let the next sync add it back
            Exclude(entry);
            Delete(id.Value);
        }
    }
}

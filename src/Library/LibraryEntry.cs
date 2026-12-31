using System.Collections.Generic;
using System.Linq;
using RecompNite.Catalog;
using RecompNite.Curated;

namespace RecompNite.Library
{
    // one game in the Playnite library, with the projects that can play it
    public class LibraryEntry
    {
        public string GameId { get; set; }
        public string Name { get; set; }
        public string Origin { get; set; }
        public bool IsCurated { get; set; }
        public CuratedEntry Curated { get; set; }
        public RlTitle Title { get; set; }
        // set when the entry is one game of a port that lists several
        public RlSubGame SubGame { get; set; }
        public IReadOnlyList<RlApp> Projects { get; set; }
        public string DefaultProjectId { get; set; }
        public bool HasCommunity => Projects.Any(p => p.Community);
        // no catalog lists a port of it
        public bool CommunityOnly => Projects.All(p => p.Community);
    }
}

using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RecompNite.Catalog;

namespace RecompNite.Curated
{
    public class CuratedList
    {
        [JsonProperty("version")] public int Version { get; set; }
        [JsonProperty("titles")] public List<CuratedEntry> Titles { get; set; } = new List<CuratedEntry>();
        // kept raw and read by CommunityPorts, so an entry of an odd shape never costs the player the whole list
        [JsonProperty("community")] public JToken Community { get; set; }
    }

    public class CuratedEntry
    {
        [JsonProperty("title")] public string Title { get; set; }
        [JsonProperty("app")] public string App { get; set; }
        [JsonProperty("pick")] public string Pick { get; set; }
        [JsonProperty("addProjects")] public List<string> AddProjects { get; set; }
        [JsonProperty("note")] public string Note { get; set; }
        // an RlAi with an empty Uses list means "checked: no AI"
        [JsonProperty("ai")] public RlAi Ai { get; set; }
        // none, online, local or both
        [JsonProperty("multiplayer")] public string Multiplayer { get; set; }
        [JsonProperty("rating")] public string Rating { get; set; }
        [JsonProperty("saves")] public List<string> Saves { get; set; }
        // installer, archive or single-exe; overrides what the file extension suggests
        [JsonProperty("kind")] public string Kind { get; set; }
    }
}

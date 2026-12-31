using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RecompNite.Catalog
{
    public class RlCatalog
    {
        [JsonProperty("catalogVersion")] public int CatalogVersion { get; set; }
        [JsonProperty("apps")] public List<RlApp> Apps { get; set; } = new List<RlApp>();
        [JsonProperty("titles")] public List<RlTitle> Titles { get; set; } = new List<RlTitle>();
        [JsonProperty("origins")] public List<RlOrigin> Origins { get; set; } = new List<RlOrigin>();
        [JsonProperty("replaced")] public Dictionary<string, string> Replaced { get; set; } = new Dictionary<string, string>();
        // each platform's case-top strip, by origin
        [JsonIgnore] public Dictionary<string, PlatformLabel> Labels { get; set; } = new Dictionary<string, PlatformLabel>(StringComparer.OrdinalIgnoreCase);
        public PlatformLabel LabelFor(string origin) => origin != null && Labels.TryGetValue(origin, out var label) ? label : null;
        // entries that did not fit the expected shape and were left out
        [JsonIgnore] public int SkippedEntries { get; set; }
    }

    public class RlOrigin
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("name")] public string Name { get; set; }
    }

    public class RlTitle
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("origin")] public string Origin { get; set; }
        // "pc:<appId>"
        [JsonProperty("pick")] public string Pick { get; set; }
        [JsonProperty("why")] public string Why { get; set; }
        [JsonProperty("pc"), JsonConverter(typeof(LenientStringListConverter))] public List<string> Pc { get; set; } = new List<string>();
    }

    public class RlApp
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("game")] public string Game { get; set; }
        [JsonProperty("origin")] public string Origin { get; set; }
        // "owner/name" on GitHub; the parser puts the host in front of any other (see RepoAddress)
        [JsonProperty("repo")] public string Repo { get; set; }
        [JsonProperty("host")] public string Host { get; set; }
        // who makes the port, as the catalog names them
        [JsonProperty("author")] public string Author { get; set; }
        [JsonProperty("version")] public string Version { get; set; }
        [JsonProperty("tag")] public string Tag { get; set; }
        [JsonProperty("released")] public string Released { get; set; }
        // the port's latest release, to the second (UTC), and its first; the port's dates, never the game's
        [JsonProperty("released_at")] public string ReleasedAt { get; set; }
        [JsonProperty("first")] public string First { get; set; }
        // the day RecompLauncher added the port to its catalog
        [JsonProperty("added")] public string Added { get; set; }
        // the title this app belongs to, null when it has none
        [JsonProperty("title")] public string Title { get; set; }
        [JsonProperty("stars")] public int Stars { get; set; }
        [JsonProperty("releases")] public int Releases { get; set; }
        [JsonProperty("issues")] public int Issues { get; set; }
        // the catalog publishes a count, sometimes a number and sometimes null
        [JsonProperty("players")] public string Players { get; set; }
        [JsonProperty("blurb")] public string Blurb { get; set; }
        [JsonProperty("needs")] public string Needs { get; set; }
        [JsonProperty("license")] public string License { get; set; }
        [JsonProperty("status")] public string Status { get; set; }
        [JsonProperty("status_note")] public string StatusNote { get; set; }
        [JsonProperty("archived")] public bool? Archived { get; set; }
        [JsonProperty("soon")] public bool Soon { get; set; }
        [JsonProperty("installer")] public bool Installer { get; set; }
        [JsonProperty("systems"), JsonConverter(typeof(LenientStringListConverter))] public List<string> Systems { get; set; }
        [JsonProperty("assets"), JsonConverter(typeof(LenientStringMapConverter))] public Dictionary<string, string> Assets { get; set; }
        [JsonProperty("files")] public Dictionary<string, RlFile> Files { get; set; }
        [JsonProperty("tags"), JsonConverter(typeof(LenientStringListConverter))] public List<string> Tags { get; set; }
        [JsonProperty("features"), JsonConverter(typeof(LenientStringListConverter))] public List<string> Features { get; set; }
        [JsonProperty("ai")] public RlAi Ai { get; set; }
        [JsonProperty("about")] public RlAbout About { get; set; }
        [JsonProperty("icon")] public string Icon { get; set; }
        [JsonProperty("cover")] public string Cover { get; set; }
        [JsonProperty("hero")] public string Hero { get; set; }
        [JsonProperty("boot")] public RlBoot Boot { get; set; }
        // the app's embedded launch manifest
        [JsonProperty("launcher")] public RlManifest Launcher { get; set; }
        [JsonProperty("games")] public List<RlSubGame> Games { get; set; }
        // RecompHaven's entry for the same repository, null when it lists none
        [JsonIgnore] public HavenProject Haven { get; set; }
        // from the owner's list of suggested ports, not from this catalog
        [JsonIgnore] public bool Community { get; set; }
        // its page on Quiver, where players report how it runs; null when the entry names none
        [JsonIgnore] public string QuiverUrl { get; set; }
    }

    public class RlFile
    {
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("sha256")] public string Sha256 { get; set; }
        [JsonProperty("scan")] public string Scan { get; set; }
    }

    public class RlAi
    {
        [JsonProperty("uses"), JsonConverter(typeof(LenientStringListConverter))] public List<string> Uses { get; set; }
        [JsonProperty("by")] public string By { get; set; }
        [JsonProperty("note")] public string Note { get; set; }
    }

    public class RlAbout
    {
        [JsonProperty("igdb")] public long? Igdb { get; set; }
        [JsonProperty("url")] public string Url { get; set; }
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("released")] public string Released { get; set; }
        [JsonProperty("summary")] public string Summary { get; set; }
        [JsonProperty("developer")] public string Developer { get; set; }
        [JsonProperty("publisher")] public string Publisher { get; set; }
        [JsonProperty("genres"), JsonConverter(typeof(LenientStringListConverter))] public List<string> Genres { get; set; }
        [JsonProperty("series")] public string Series { get; set; }
        [JsonProperty("modes"), JsonConverter(typeof(LenientStringListConverter))] public List<string> Modes { get; set; }
        // the game's rating on IGDB, out of 100
        [JsonProperty("rating")] public double? Rating { get; set; }
    }

    public class RlBoot
    {
        [JsonProperty("kind")] public string Kind { get; set; }
        [JsonProperty("start")] public string Start { get; set; }
        [JsonProperty("start_is")] public string StartIs { get; set; }
        [JsonProperty("player_note")] public string PlayerNote { get; set; }
        [JsonProperty("multiplayer")] public string Multiplayer { get; set; }
        [JsonProperty("files")] public RlBootFiles Files { get; set; }
        [JsonProperty("installer")] public RlBootInstaller Installer { get; set; }
    }

    public class RlBootFiles
    {
        [JsonProperty("how")] public string How { get; set; }
        [JsonProperty("accepts")] public string Accepts { get; set; }
        [JsonProperty("what")] public string What { get; set; }
    }

    public class RlBootInstaller
    {
        [JsonProperty("then_start")] public string ThenStart { get; set; }
    }

    public class RlManifest
    {
        [JsonProperty("start")] public RlStart Start { get; set; }
        [JsonProperty("prepare")] public RlPrepare Prepare { get; set; }
        [JsonProperty("game")] public RlGameInput Game { get; set; }
        [JsonProperty("saves"), JsonConverter(typeof(LenientStringListConverter))] public List<string> Saves { get; set; }
        // kept raw and read leniently by FolderActions, so one port's odd shape never fails the catalog
        [JsonProperty("folders")] public JToken Folders { get; set; }
        [JsonProperty("actions")] public JToken Actions { get; set; }
    }

    public class RlStart
    {
        [JsonProperty("program"), JsonConverter(typeof(LenientStringListConverter))] public List<string> Program { get; set; }
        [JsonProperty("args"), JsonConverter(typeof(LenientStringListConverter))] public List<string> Args { get; set; }
        [JsonProperty("env"), JsonConverter(typeof(LenientStringMapConverter))] public Dictionary<string, string> Env { get; set; }
    }

    public class RlPrepare
    {
        [JsonProperty("program"), JsonConverter(typeof(LenientStringListConverter))] public List<string> Program { get; set; }
        [JsonProperty("args"), JsonConverter(typeof(LenientStringListConverter))] public List<string> Args { get; set; }
        [JsonProperty("env"), JsonConverter(typeof(LenientStringMapConverter))] public Dictionary<string, string> Env { get; set; }
        [JsonProperty("label")] public string Label { get; set; }
        [JsonProperty("timeout")] public int? Timeout { get; set; }
        // the setup step runs again only when this changes; absent means it follows the release
        [JsonProperty("version")] public string Version { get; set; }
    }

    public class RlGameInput
    {
        [JsonProperty("kind")] public string Kind { get; set; }
        [JsonProperty("label")] public string Label { get; set; }
        // an object of checks for the player's file (the catalog sometimes publishes an empty list instead)
        [JsonProperty("check")] public JToken Check { get; set; }

        // the file a chosen folder must hold, relative to it; null when the manifest names none
        [JsonIgnore]
        public string CheckFile => (Check as JObject)?["file"]?.Type == JTokenType.String ? (string)Check["file"] : null;
    }

    public class RlSubGame
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("about")] public RlAbout About { get; set; }
        [JsonProperty("icon")] public string Icon { get; set; }
        [JsonProperty("cover")] public string Cover { get; set; }
        [JsonProperty("hero")] public string Hero { get; set; }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RecompNite.Catalog;
using RecompNite.Launch;
using RecompNite.Library;

namespace RecompNite.Install
{
    // one game RecompLauncher installed, as its library.json records it
    public class LauncherInstall
    {
        public string Id { get; set; }
        public string Tag { get; set; }
        // null when the library names none
        public string Folder { get; set; }
        // relative to Folder; null when RecompLauncher left it to the manifest
        public string Program { get; set; }
        public string GameFile { get; set; }
        // its setup finished on this release
        public bool SetUp { get; set; }
        public bool Verified { get; set; }
        public long PlayedSeconds { get; set; }
        // Unix seconds; 0 for never
        public long LastPlayed { get; set; }
    }

    // play time RecompLauncher recorded that Playnite has not had yet
    public class LauncherPlay
    {
        public string AppId { get; set; }
        public long Seconds { get; set; }
        // Unix seconds; 0 for never
        public long LastPlayed { get; set; }
    }

    public class LauncherSyncPlan
    {
        // new and changed records of RecompLauncher's installs
        public List<InstallRecord> Put { get; } = new List<InstallRecord>();
        // app ids of RecompLauncher's records it no longer lists, or whose folder is gone
        public List<string> Drop { get; } = new List<string>();
        public List<LauncherPlay> Played { get; } = new List<LauncherPlay>();
        // RecompLauncher's play time totals to remember as counted, once Played is in Playnite
        public Dictionary<string, long> Counted { get; } = new Dictionary<string, long>();

        // installs not picked up, and why; for the log only
        public List<(string Id, string Reason)> Skipped { get; } = new List<(string, string)>();

        public bool IsEmpty => Put.Count == 0 && Drop.Count == 0 && Counted.Count == 0;
    }

    // RecompLauncher's library.json, read only. Its installs become records RecompNite plays from but never deletes or
    // updates (Located, Launcher); a project RecompNite installed itself keeps its own record.
    public static class LauncherLibrary
    {
        // null when the file is not a library: then nothing may change, since an empty list would drop every install
        public static IReadOnlyList<LauncherInstall> Read(string json)
        {
            JObject root;
            try { root = JObject.Parse(json ?? ""); }
            catch (JsonException) { return null; }

            var list = new List<LauncherInstall>();
            if (!(root["installed"] is JObject installed)) return list;
            foreach (var property in installed.Properties())
            {
                if (!(property.Value is JObject o)) continue;
                var tag = Text(o["tag"]);
                list.Add(new LauncherInstall
                {
                    Id = Text(o["id"]) ?? property.Name,
                    Tag = tag,
                    Folder = Text(o["path"]),
                    Program = Text(o["exe"]),
                    GameFile = Text((o["setup_inputs"] as JObject)?["game"]),
                    SetUp = tag != null && Text(o["set_up"]) == tag,
                    Verified = o["verified"]?.Type == JTokenType.Boolean && (bool)o["verified"],
                    PlayedSeconds = Number(o["played_secs"]),
                    LastPlayed = Number(o["last_played"])
                });
            }
            return list;
        }

        // RecompLauncher's play time per app id, of its installs and of the games taken out of it (it keeps theirs apart);
        // null when the file is not a library
        public static IReadOnlyDictionary<string, LauncherPlay> ReadPlayed(string json)
        {
            JObject root;
            try { root = JObject.Parse(json ?? ""); }
            catch (JsonException) { return null; }

            var played = new Dictionary<string, LauncherPlay>();
            void Add(string id, JToken token)
            {
                if (id == null || !(token is JObject o)) return;
                var seconds = Number(o["played_secs"]);
                if (seconds > 0) played[id] = new LauncherPlay { AppId = id, Seconds = seconds, LastPlayed = Number(o["last_played"]) };
            }
            foreach (var p in (root["removed_play_history"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>()) Add(p.Name, p.Value);
            foreach (var p in (root["installed"] as JObject)?.Properties() ?? Enumerable.Empty<JProperty>()) Add(Text((p.Value as JObject)?["id"]) ?? p.Name, p.Value);
            return played;
        }

        // the player asked for RecompLauncher's time on a game's projects: what Playnite has not counted yet, and the totals
        // to note once it has. A lower total (RecompLauncher reset it) adds nothing, and later play counts from there.
        public static LauncherSyncPlan Pull(IReadOnlyDictionary<string, LauncherPlay> played, IEnumerable<string> appIds,
            IReadOnlyDictionary<string, long> counted)
        {
            var plan = new LauncherSyncPlan();
            foreach (var id in appIds.Distinct())
            {
                if (!played.TryGetValue(id, out var play)) continue;
                counted.TryGetValue(id, out var already);
                if (play.Seconds > already)
                    plan.Played.Add(new LauncherPlay { AppId = id, Seconds = play.Seconds - already, LastPlayed = play.LastPlayed });
                if (play.Seconds != already) plan.Counted[id] = play.Seconds;
            }
            return plan;
        }

        // app: the catalog's project of an id, null when it lists none; program: RecompNite's own guess when the record names none;
        // counted: RecompLauncher's play time total per app id as far as Playnite already has it
        public static LauncherSyncPlan Plan(IReadOnlyList<LauncherInstall> launcher, IReadOnlyList<InstallRecord> records,
            IReadOnlyDictionary<string, long> counted, Func<string, RlApp> app, Func<string, bool> folderExists, Func<RlApp, string, string> program)
        {
            var plan = new LauncherSyncPlan();
            var mine = records.GroupBy(r => r.AppId).ToDictionary(g => g.Key, g => g.First());
            var kept = new HashSet<string>();
            foreach (var install in launcher)
            {
                var project = string.IsNullOrEmpty(install.Id) ? null : app(install.Id);
                if (project == null) { plan.Skipped.Add((install.Id, "RecompNite does not list it")); continue; }
                if (kept.Contains(install.Id)) continue;
                mine.TryGetValue(install.Id, out var existing);
                if (existing != null && !existing.Launcher) { plan.Skipped.Add((install.Id, "installed with RecompNite")); continue; }

                var folder = InstallPaths.Full(install.Folder)?.TrimEnd(Path.DirectorySeparatorChar);
                if (folder == null || !folderExists(folder)) { plan.Skipped.Add((install.Id, "its folder is missing")); continue; }
                var relative = install.Program == null ? null : InstallPaths.RelativeInside(folder, Combine(folder, install.Program));
                relative = relative ?? program(project, folder);
                if (relative == null) { plan.Skipped.Add((install.Id, "its program was not found")); continue; }

                var record = existing?.Copy() ?? new InstallRecord { AppId = install.Id, Kind = DownloadKind.Archive };
                record.Folder = folder;
                record.Tag = install.Tag;
                record.Program = relative;
                record.Checked = install.Verified;
                record.Located = true;
                record.Launcher = true;
                if (!string.IsNullOrEmpty(install.GameFile)) record.GameFilePath = install.GameFile;
                if (install.SetUp) record.PrepareDoneForTag = LaunchPlanner.PrepareDoneMark(project, record);

                kept.Add(install.Id);
                if (existing == null || !Same(existing, record)) plan.Put.Add(record);

                // kept apart from the record, so a game that drops out and comes back is not counted twice. One picked up
                // before 0.3.0 had its time added once and nothing noted: it counts from now.
                var known = counted.TryGetValue(install.Id, out var already);
                if (!known) already = existing != null ? install.PlayedSeconds : 0;
                if (install.PlayedSeconds > already)
                    plan.Played.Add(new LauncherPlay { AppId = install.Id, Seconds = install.PlayedSeconds - already, LastPlayed = install.LastPlayed });
                // a lower total (RecompLauncher reset it) is noted too, so later play counts from there
                if (!known || install.PlayedSeconds != already) plan.Counted[install.Id] = install.PlayedSeconds;
            }
            plan.Drop.AddRange(records.Where(r => r.Launcher && !kept.Contains(r.AppId)).Select(r => r.AppId));
            return plan;
        }

        // What the log says of a sync. Ids and reasons only: players post their logs, and folders can hold their names.
        public static string Report(IReadOnlyList<LauncherInstall> launcher, LauncherSyncPlan plan)
        {
            var skipped = new HashSet<string>(plan.Skipped.Select(s => s.Id));
            var picked = launcher.Select(i => i.Id).Where(id => !skipped.Contains(id)).ToList();
            return "RecompLauncher lists " + launcher.Count + " installed. Picked up: " + (picked.Count == 0 ? "none" : string.Join(", ", picked))
                + ". Skipped: " + (plan.Skipped.Count == 0 ? "none" : string.Join(", ", plan.Skipped.Select(s => s.Id + " (" + s.Reason + ")"))) + ".";
        }

        private static bool Same(InstallRecord a, InstallRecord b) =>
            a.Folder == b.Folder && a.Tag == b.Tag && a.Program == b.Program && a.Checked == b.Checked
            && a.GameFilePath == b.GameFilePath && a.PrepareDoneForTag == b.PrepareDoneForTag;

        private static string Combine(string folder, string program)
        {
            try { return Path.Combine(folder, program); }
            catch (ArgumentException) { return null; }
        }

        private static string Text(JToken token) => token?.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)token) ? (string)token : null;

        private static long Number(JToken token) => (token as JValue)?.Value is long n && n > 0 ? n : 0;
    }
}

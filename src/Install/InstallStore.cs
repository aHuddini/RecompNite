using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using RecompNite.Common;

namespace RecompNite.Install
{
    public class InstallStore
    {
        private class State
        {
            public List<InstallRecord> Installs { get; set; } = new List<InstallRecord>();
            // Playnite game id -> chosen catalog app id
            public Dictionary<string, string> Selections { get; set; } = new Dictionary<string, string>();
            // Playnite game ids the player added to the library themselves; the library sync never removes them
            public HashSet<string> Kept { get; set; } = new HashSet<string>();
            // app id -> RecompLauncher's play time total, in seconds, already added to Playnite
            public Dictionary<string, long> LauncherPlayed { get; set; } = new Dictionary<string, long>();
            // Playnite game ids of the month's new games a notification already named
            public HashSet<string> ToldNew { get; set; } = new HashSet<string>();
        }

        private static readonly JsonSerializerSettings _json = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            Converters = { new StringEnumConverter() }
        };

        private readonly string _filePath;
        private readonly object _lock = new object();
        private State _state;

        public InstallStore(string filePath)
        {
            _filePath = filePath;
            _state = Load();
        }

        public InstallRecord Get(string appId)
        {
            lock (_lock) return _state.Installs.FirstOrDefault(r => r.AppId == appId);
        }

        public IReadOnlyList<InstallRecord> All()
        {
            lock (_lock) return _state.Installs.ToList();
        }

        public void Put(InstallRecord r)
        {
            lock (_lock)
            {
                _state.Installs.RemoveAll(x => x.AppId == r.AppId);
                _state.Installs.Add(r);
                Save();
            }
        }

        public void Remove(string appId)
        {
            lock (_lock)
            {
                if (_state.Installs.RemoveAll(x => x.AppId == appId) > 0) Save();
            }
        }

        public string SelectedProject(string gameId)
        {
            lock (_lock) return _state.Selections.TryGetValue(gameId, out var appId) ? appId : null;
        }

        public void SelectProject(string gameId, string appId)
        {
            lock (_lock)
            {
                _state.Selections[gameId] = appId;
                Save();
            }
        }

        public void Keep(string gameId)
        {
            lock (_lock)
            {
                if (_state.Kept.Add(gameId)) Save();
            }
        }

        public void Unkeep(string gameId)
        {
            lock (_lock)
            {
                if (_state.Kept.Remove(gameId)) Save();
            }
        }

        public HashSet<string> Kept()
        {
            lock (_lock) return new HashSet<string>(_state.Kept);
        }

        public Dictionary<string, long> LauncherPlayed()
        {
            lock (_lock) return new Dictionary<string, long>(_state.LauncherPlayed);
        }

        public HashSet<string> ToldNew()
        {
            lock (_lock) return new HashSet<string>(_state.ToldNew);
        }

        // the month's new games, now all told; games of earlier months drop out
        public void NoteToldNew(IEnumerable<string> gameIds)
        {
            lock (_lock)
            {
                _state.ToldNew = new HashSet<string>(gameIds);
                Save();
            }
        }

        public void NoteLauncherPlayed(IReadOnlyDictionary<string, long> totals)
        {
            if (totals.Count == 0) return;
            lock (_lock)
            {
                foreach (var t in totals) _state.LauncherPlayed[t.Key] = t.Value;
                Save();
            }
        }

        // Records and selections of projects the catalog renamed (old id -> new id, chains followed) move to the new id.
        // A record stays where it is when the new id already has one. Returns the ids that moved, old -> new.
        public IReadOnlyList<KeyValuePair<string, string>> FollowRenames(IDictionary<string, string> replaced)
        {
            var moved = new List<KeyValuePair<string, string>>();
            if (replaced == null || replaced.Count == 0) return moved;
            lock (_lock)
            {
                foreach (var r in _state.Installs)
                {
                    var to = Renamed(r.AppId, replaced);
                    if (to == null || _state.Installs.Any(x => x.AppId == to)) continue;
                    moved.Add(new KeyValuePair<string, string>(r.AppId, to));
                    r.AppId = to;
                }
                var selections = 0;
                foreach (var gameId in _state.Selections.Keys.ToList())
                {
                    var to = Renamed(_state.Selections[gameId], replaced);
                    if (to == null) continue;
                    _state.Selections[gameId] = to;
                    selections++;
                }
                if (moved.Count + selections > 0) Save();
            }
            return moved;
        }

        // the id a renamed project has now; null when it was not renamed
        private static string Renamed(string id, IDictionary<string, string> replaced)
        {
            string to = null;
            for (var hop = 0; hop <= Constants.MaxReplacedHops && id != null && replaced.TryGetValue(id, out var next) && next != id; hop++)
                to = id = next;
            return to;
        }

        private State Load()
        {
            if (!File.Exists(_filePath)) return new State();
            try
            {
                var state = JsonConvert.DeserializeObject<State>(File.ReadAllText(_filePath), _json);
                if (state != null)
                {
                    if (state.Installs == null) state.Installs = new List<InstallRecord>();
                    if (state.Selections == null) state.Selections = new Dictionary<string, string>();
                    if (state.Kept == null) state.Kept = new HashSet<string>();
                    if (state.LauncherPlayed == null) state.LauncherPlayed = new Dictionary<string, long>();
                    if (state.ToldNew == null) state.ToldNew = new HashSet<string>();
                    return state;
                }
            }
            catch (JsonException) { }
            // keep the unreadable file for the player to recover from
            File.Copy(_filePath, _filePath + ".bad", true);
            File.Delete(_filePath);
            return new State();
        }

        private void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath));
            AtomicFile.WriteAllText(_filePath, JsonConvert.SerializeObject(_state, _json));
        }
    }
}

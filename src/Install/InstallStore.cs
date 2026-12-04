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

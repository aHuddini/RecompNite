using System;
using System.Collections.Generic;
using Playnite.SDK;
using RecompNite.Saves;

namespace RecompNite.Playnite
{
    // one installed project's saves: where they are and where their backups go. Made on the UI thread, where the catalog
    // may be loaded; its methods only touch the disk, so they may run on any thread and never throw.
    public class GameSaves
    {
        private static readonly ILogger _logger = LogManager.GetLogger();

        private readonly SaveBackupService _service;
        private readonly string _appId;
        private readonly IReadOnlyList<string> _paths;

        // service is null when no install folder is set
        public GameSaves(SaveBackupService service, string appId, IReadOnlyList<string> paths)
        {
            _service = service;
            _appId = appId;
            _paths = paths;
        }

        // false when RecompNite cannot say where the game keeps its saves
        public bool Known => _paths.Count > 0;

        // the backup the last BackUp made; null when there was nothing to copy
        public SaveBackup Made { get; private set; }

        // how many files the last Restore wrote
        public int Restored { get; private set; }

        // null when it worked or there was nothing to back up; else a plain sentence
        public string BackUp()
        {
            if (!Known) return null;
            return Run(() => Made = _service.Backup(_appId, _paths));
        }

        // returns once a backup or restore of this project that is running has finished, so nothing is deleted under it
        public void WaitIdle()
        {
            try { _service?.WaitIdle(_appId); }
            catch (Exception ex) { _logger.Error(ex, "Could not wait for the save backup of " + _appId + "."); }
        }

        // newest first; empty when there are none or the location is unknown
        public IReadOnlyList<SaveBackup> List()
        {
            try { return Known && _service != null ? _service.List(_appId) : new List<SaveBackup>(); }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not list the save backups of " + _appId + ".");
                return new List<SaveBackup>();
            }
        }

        // null when it worked; else a plain sentence. The files written are in Restored.
        public string Restore(string backupId)
        {
            if (!Known) return "RecompNite does not know where this game keeps its saves.";
            return Run(() => Restored = _service.Restore(_appId, backupId, _paths));
        }

        private string Run(Action work)
        {
            if (_service == null) return "Choose an install folder in RecompNite's settings first.";
            try
            {
                work();
                return null;
            }
            catch (SaveBackupException ex)
            {
                return ex.Message;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Save backup for " + _appId + " failed.");
                return "Could not copy the saves. " + ex.Message;
            }
        }
    }
}

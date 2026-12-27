using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Playnite.SDK;
using Playnite.SDK.Models;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Library;
using RecompNite.Net;
using RecompNite.UI;

namespace RecompNite.Playnite
{
    // what the player sees of an update and of the release history. Both run on the UI thread, from the game menu or a notification.
    public class UpdateActions
    {
        private static readonly ILogger _logger = LogManager.GetLogger();

        private readonly PortHost _host;
        // app ids being updated now
        private readonly HashSet<string> _updating = new HashSet<string>();

        public UpdateActions(PortHost host)
        {
            _host = host;
        }

        // Old tag stays recorded unless every step worked; a failure is shown as a sentence. Returns true when updated.
        public bool Update(Game game, LibraryEntry entry, RlApp app)
        {
            var dialogs = _host.Dialogs;
            var record = _host.Installs.Get(app.Id);
            var name = RecompNiteInstallController.ProjectName(app);
            if (record?.Folder == null)
            {
                dialogs.ShowErrorMessage(game.Name + " is not installed.", game.Name);
                return false;
            }
            if (record.Launcher)
            {
                dialogs.ShowMessage("RecompLauncher installed " + game.Name + ". Update it there.", game.Name);
                return false;
            }
            if (game.IsRunning || game.IsLaunching)
            {
                dialogs.ShowMessage("Close " + game.Name + " before updating it.", game.Name);
                return false;
            }
            if (!_updating.Add(app.Id))
            {
                dialogs.ShowMessage(game.Name + " is already being updated.", game.Name);
                return false;
            }
            try { return Run(game, entry, app, record, name); }
            finally { _updating.Remove(app.Id); }
        }

        private bool Run(Game game, LibraryEntry entry, RlApp app, InstallRecord record, string name)
        {
            var dialogs = _host.Dialogs;
            GhRelease latest = null;
            var checkResult = dialogs.ActivateGlobalProgress(async a =>
            {
                a.Text = "Checking " + name + " for updates…";
                a.IsIndeterminate = true;
                latest = GitHubReleasesClient.Latest(await _host.Installer.GitHub.GetReleasesAsync(app.Repo, false, a.CancelToken).ConfigureAwait(false));
            }, new GlobalProgressOptions("Checking " + name + " for updates…", true));
            if (checkResult.Canceled) return false;
            if (checkResult.Error != null) return Failed(game, checkResult.Error);
            if (!UpdateService.IsUpdate(record, latest))
            {
                dialogs.ShowMessage(game.Name + " is up to date" + (string.IsNullOrWhiteSpace(record.Tag) ? "." : " (" + record.Tag + ")."), game.Name);
                return false;
            }

            // RecompNite did not put the files there, so it asks before it replaces any
            if (record.Located && dialogs.ShowMessage("RecompNite did not install " + game.Name + ". Update the files in\n" + record.Folder
                    + "\nto " + latest.TagName + "? Files it replaces are copied to a backup folder there first.", game.Name,
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return false;

            if (!RecompNiteInstallController.ConfirmScan(dialogs, app, game.Name, "Update anyway")
                || !RecompNiteInstallController.ConfirmUnvettedUpdate(_host, app, record, game.Name)) return false;

            var saves = _host.Saves.Of(game.GameId, record);
            string saveFailure = null;
            dialogs.ActivateGlobalProgress(a => saveFailure = saves.BackUp(), new GlobalProgressOptions("Backing up the saves of " + game.Name + "…", false));
            if (saveFailure != null)
            {
                var anyway = new MessageBoxOption("Update anyway");
                var choice = dialogs.ShowMessage(saveFailure + "\n\nThe saves were not backed up.", game.Name, MessageBoxImage.Warning,
                    new List<MessageBoxOption> { anyway, new MessageBoxOption("Cancel", true, true) });
                if (choice != anyway) return false;
            }

            return Apply(game, entry, app, record, latest, name);
        }

        private bool Apply(Game game, LibraryEntry entry, RlApp app, InstallRecord record, GhRelease latest, string name)
        {
            var dialogs = _host.Dialogs;
            var curatedKind = entry.IsCurated && app.Id == entry.DefaultProjectId ? entry.Curated?.Kind : null;

            // refused before anything is downloaded
            var backupDir = UpdateService.BackupDir(record.Folder, record.Tag, DateTime.Now);
            var refusal = backupDir == null ? "RecompNite cannot make a backup folder in " + record.Folder + "."
                : UpdateService.BackupRefusal(record.Folder, backupDir);
            if (refusal != null)
            {
                dialogs.ShowErrorMessage(refusal, game.Name);
                return false;
            }

            InstallResult download = null;
            var kind = DownloadKind.Unsupported;
            try
            {
                var result = dialogs.ActivateGlobalProgress(async a =>
                {
                    a.Text = "Downloading " + name + " " + latest.TagName + "…";
                    a.ProgressMaxValue = 100;
                    a.IsIndeterminate = false;
                    download = await _host.Installer.DownloadAsync(app, latest,
                        new RecompNiteInstallController.Reporter(f => a.CurrentProgressValue = f * 100), a.CancelToken).ConfigureAwait(false);

                    kind = DownloadKindResolver.Resolve(app, download.Asset.Name, curatedKind);
                    // Playnite's Cancel only cancels the token; once it is pressed nothing is replaced or launched
                    a.CancelToken.ThrowIfCancellationRequested();
                    if (kind == DownloadKind.Unsupported) throw new InvalidOperationException("RecompNite cannot install this kind of download.");
                    if (kind != DownloadKind.Installer && !Directory.Exists(record.Folder))
                        throw new InvalidOperationException("The folder " + record.Folder + " is gone. Install " + game.Name + " again.");
                }, new GlobalProgressOptions("Updating " + name + "…", true));

                // only the player's Cancel is silent; a timeout also surfaces as a cancellation
                if (result.Canceled) return false;
                if (result.Error != null) return Failed(game, result.Error);

                var folder = record.Folder;
                if (kind == DownloadKind.Installer)
                {
                    folder = RecompNiteInstallController.RunInstaller(dialogs, app, download.FilePath, game.Name);
                    if (folder == null) return false;
                }
                else
                {
                    // a file replace is not cut off half-way, so Cancel is not offered; a failure is rolled back and shown
                    var apply = dialogs.ActivateGlobalProgress(a =>
                    {
                        a.Text = "Updating files…";
                        UpdateService.ApplyFiles(_host.Installer, kind, download.FilePath, record.Folder, record.Program, backupDir, ProgramResolver.CatalogTopFolders(app));
                    }, new GlobalProgressOptions("Updating " + name + "…", false));
                    if (apply.Error != null) return Failed(game, apply.Error);
                }

                // the manifest's program first: an update may rename it, and the old file stays behind in the folder
                var program = kind == DownloadKind.SingleProgram ? Path.GetFileName(download.FilePath)
                    : ProgramResolver.Resolve(app, folder)
                        ?? ProgramResolver.Find(folder, record.Program)
                        ?? RecompNiteInstallController.AskForProgram(dialogs, folder, app, game.Name);
                if (program == null)
                {
                    dialogs.ShowErrorMessage("The files were updated, but RecompNite does not know which program starts " + name
                        + ". " + game.Name + " is still recorded as " + (record.Tag ?? "installed before RecompNite") + ".", game.Name);
                    return false;
                }

                var updated = record.Copy();
                updated.Tag = latest.TagName;
                updated.Program = program;
                updated.Kind = kind;
                updated.Checked = download.Checked;
                updated.UnscannedAccepted |= ScanPolicy.Unvetted(app);
                updated.Folder = folder;
                _host.Installs.Put(updated);
                if (folder != record.Folder) _host.MarkInstalled(game.Id, updated);

                if (kind != DownloadKind.Installer) Prune(record.Folder);
                _host.ClearUpdateNotice(app.Id);
                _host.Notify(game.Name + ": updated " + name + " to " + latest.TagName + ".");
                return true;
            }
            finally
            {
                if (download != null) RecompNiteInstallController.TryDeleteFolder(Path.GetDirectoryName(download.FilePath));
            }
        }

        private static void Prune(string folder)
        {
            try { UpdateService.PruneBackups(folder, UpdateService.KeepBackups); }
            catch (Exception ex) { _logger.Warn(ex, "Could not remove old update backups in " + folder + "."); }
        }

        private bool Failed(Game game, Exception error)
        {
            _logger.Error(error, "Update of " + game.GameId + " failed.");
            _host.Dialogs.ShowErrorMessage("Could not update " + game.Name + ". " + PortInstaller.FailureReason(error), game.Name);
            return false;
        }

        public void ShowHistory(Game game, LibraryEntry entry, RlApp app, bool delisted)
        {
            var dialogs = _host.Dialogs;
            IReadOnlyList<GhRelease> releases = null;
            var result = dialogs.ActivateGlobalProgress(async a =>
            {
                a.Text = "Loading the releases of " + RecompNiteInstallController.ProjectName(app) + "…";
                a.IsIndeterminate = true;
                releases = await _host.Installer.GitHub.GetReleasesAsync(app.Repo, false, a.CancelToken).ConfigureAwait(false);
            }, new GlobalProgressOptions("Loading the releases…", true));
            if (result.Canceled) return;
            if (result.Error != null)
            {
                _logger.Error(result.Error, "Release history of " + game.GameId + " failed.");
                dialogs.ShowErrorMessage("Could not load the release history of " + game.Name + ". " + PortInstaller.FailureReason(result.Error), game.Name);
                return;
            }

            var rows = ReleaseRow.Build(releases);
            if (rows.Count == 0)
            {
                dialogs.ShowMessage(game.Name + " has no releases.", game.Name);
                return;
            }
            var pills = PillBuilder.For(entry, app, _host.Installs.Get(app.Id), GitHubReleasesClient.Latest(releases)?.TagName, delisted);
            ReleaseHistoryWindow.Show(dialogs, game.Name, pills, rows);
        }
    }
}

using System;
using System.IO;
using System.Windows;
using Playnite.SDK;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using RecompNite.Install;
using RecompNite.Library;

namespace RecompNite.Playnite
{
    public class RecompNiteUninstallController : UninstallController
    {
        private static readonly ILogger _logger = LogManager.GetLogger();

        private readonly PortHost _host;

        public RecompNiteUninstallController(Game game, PortHost host) : base(game)
        {
            Name = "Uninstall with RecompNite";
            _host = host;
        }

        public override void Uninstall(UninstallActionArgs args)
        {
            bool done;
            try { done = Run(); }
            catch (Exception ex)
            {
                _logger.Error(ex, "Uninstall of " + Game.GameId + " failed.");
                _host.Dialogs.ShowErrorMessage("Could not uninstall " + Game.Name + ". " + ex.Message, Game.Name);
                done = false;
            }

            if (done) InvokeOnUninstalled();
            else _host.UninstallCancelled(Game.Id);
        }

        // true when the game is no longer installed
        private bool Run()
        {
            var appId = _host.Installs.SelectedProject(Game.GameId);
            var record = appId == null ? null : _host.Installs.Get(appId);
            // nothing recorded means nothing of RecompNite's to remove
            if (record?.Folder == null) return true;

            if (record.Kind == DownloadKind.Installer) return RunUninstaller(record);

            // a folder located outside the install root belongs to the player, not to RecompNite
            if (!InstallPaths.CanDeleteFolder(_host.InstallRoot(), record.Folder))
            {
                if (!Confirm("Remove " + Game.Name + " from RecompNite? Its folder stays where it is:\n" + record.Folder)) return false;
                _host.BackUpSaves(record);
                _host.Installs.Remove(record.AppId);
                return true;
            }

            if (!Confirm("Uninstall " + Game.Name + "? This deletes:\n" + record.Folder)) return false;
            _host.BackUpSaves(record);
            var result = _host.Dialogs.ActivateGlobalProgress(a =>
            {
                if (Directory.Exists(record.Folder)) Directory.Delete(record.Folder, true);
            }, new GlobalProgressOptions("Uninstalling " + Game.Name + "…", false));
            if (result.Error != null)
            {
                _logger.Error(result.Error, "Could not delete " + record.Folder + ".");
                _host.Dialogs.ShowErrorMessage("Could not delete everything in " + record.Folder + ". Close anything using it and uninstall again.", Game.Name);
                return false;
            }

            _host.Installs.Remove(record.AppId);
            return true;
        }

        // RecompNite never deletes an installer's folder; the port's own uninstaller does
        private bool RunUninstaller(InstallRecord record)
        {
            var program = record.Program == null ? null : Path.Combine(record.Folder, record.Program);
            // already removed outside RecompNite
            if (program == null || !File.Exists(program))
            {
                _host.Installs.Remove(record.AppId);
                return true;
            }

            var uninstaller = UninstallerFinder.Find(record.Folder);
            if (uninstaller == null)
            {
                _host.Dialogs.ShowMessage(Game.Name + " was set up by its own installer. Remove it in Windows Settings > Apps, then uninstall it here again.", Game.Name);
                return false;
            }

            if (!Confirm("Uninstall " + Game.Name + "? Its uninstaller runs from:\n" + record.Folder)) return false;
            _host.BackUpSaves(record);
            var result = _host.Dialogs.ActivateGlobalProgress(async a =>
            {
                await InstallerRunner.RunAsync(uninstaller).ConfigureAwait(false);
            }, new GlobalProgressOptions("Waiting for the uninstaller to finish…", false));
            if (result.Error != null)
            {
                _logger.Error(result.Error, "Could not run " + uninstaller + ".");
                _host.Dialogs.ShowErrorMessage("Could not run the uninstaller. " + result.Error.Message, Game.Name);
                return false;
            }

            // some uninstallers hand over to a copy of themselves and exit at once, so the program's absence is the answer
            if (File.Exists(program))
            {
                _host.Dialogs.ShowMessage(Game.Name + " is still installed. Finish its uninstaller, then uninstall it here again.", Game.Name);
                return false;
            }

            _host.Installs.Remove(record.AppId);
            return true;
        }

        private bool Confirm(string text) =>
            _host.Dialogs.ShowMessage(text, Game.Name, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }
}

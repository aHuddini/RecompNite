using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Playnite.SDK;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Launch;
using RecompNite.Library;
using RecompNite.Net;
using RecompNite.UI;

namespace RecompNite.Playnite
{
    public class RecompNiteInstallController : InstallController
    {
        private static readonly ILogger _logger = LogManager.GetLogger();

        private readonly PortHost _host;
        private readonly bool _delisted;

        public RecompNiteInstallController(Game game, PortHost host, bool delisted) : base(game)
        {
            Name = "Install with RecompNite";
            _host = host;
            _delisted = delisted;
        }

        public override void Install(InstallActionArgs args)
        {
            InstallRecord record = null;
            try
            {
                var entry = _host.FindEntry(Game.GameId);
                if (entry == null)
                {
                    _host.Dialogs.ShowErrorMessage("RecompNite cannot find " + Game.Name + " in the catalog right now.", Game.Name);
                }
                else
                {
                    var app = ProjectPickerWindow.Pick(_host.Dialogs, Game.Name, entry, _host.CurrentProject(entry), _host.Installs.Get, _delisted, "Install");
                    if (app != null) record = InstallProject(_host, entry, app, Game.Name);
                    if (record != null) _host.Installs.SelectProject(Game.GameId, app.Id);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Install of " + Game.GameId + " failed.");
                _host.Dialogs.ShowErrorMessage("Could not install " + Game.Name + ". " + ex.Message, Game.Name);
                record = null;
            }

            if (record != null) InvokeOnInstalled(new GameInstalledEventArgs(new GameInstallationData { InstallDirectory = record.Folder }));
            else InvokeOnInstallationCancelled(new GameInstallationCancelledEventArgs());
        }

        // Installs one project and records it; null when the player cancelled or it failed (the reason already shown).
        // Shared with "Choose project…", which installs a second project alongside the first.
        public static InstallRecord InstallProject(PortHost host, LibraryEntry entry, RlApp app, string gameName)
        {
            var dialogs = host.Dialogs;
            var existing = host.Installs.Get(app.Id);
            if (existing?.Program != null && existing.Folder != null && File.Exists(Path.Combine(existing.Folder, existing.Program))) return existing;

            if (!ConfirmScan(dialogs, app, gameName, "Install anyway") || !ConfirmUnvetted(host, app, gameName)) return null;

            var root = host.InstallRoot();
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root))
            {
                dialogs.ShowErrorMessage("Choose an install folder in RecompNite's settings first.", gameName);
                return null;
            }
            if (host.AskInstallFolder?.Invoke() == true)
            {
                root = ChooseRoot(dialogs, app, root, gameName);
                if (root == null) return null;
            }
            if (!InstallPaths.TryProjectFolder(root, app.Id, out var target))
            {
                dialogs.ShowErrorMessage(ProjectName(app) + " cannot be installed: its name cannot be used as a folder name.", gameName);
                return null;
            }

            // a folder that already holds files is the player's: installed into only when they agree, and never deleted
            var place = new InstallTarget(target);
            if (place.HeldFiles && dialogs.ShowMessage(target + " already holds files. Install " + ProjectName(app) + " into it?\n\n"
                    + "Files it replaces are copied to a backup folder there first, and RecompNite will never delete this folder.", gameName,
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return null;

            var curatedKind = entry.IsCurated && app.Id == entry.DefaultProjectId ? entry.Curated?.Kind : null;
            GhRelease release = null;
            InstallResult download = null;
            var kind = DownloadKind.Unsupported;
            string folder = null;
            try
            {
                var result = dialogs.ActivateGlobalProgress(async a =>
                {
                    a.Text = "Downloading " + ProjectName(app) + "…";
                    release = await host.Installer.Releases.LatestAsync(app, a.CancelToken).ConfigureAwait(false)
                        ?? throw (ScanPolicy.OnlyScannedVersion(app) ? new ScannedVersionMissingException() : (Exception)new InvalidOperationException("The project has no release to download."));
                    a.ProgressMaxValue = 100;
                    a.IsIndeterminate = false;
                    download = await host.Installer.DownloadAsync(app, release, new Reporter(f => a.CurrentProgressValue = f * 100), a.CancelToken).ConfigureAwait(false);

                    kind = DownloadKindResolver.Resolve(app, download.Asset.Name, curatedKind);
                    // Playnite's Cancel only cancels the token; nothing may launch or be placed once it is pressed
                    a.CancelToken.ThrowIfCancellationRequested();
                    if (kind == DownloadKind.Installer) return;
                    if (kind == DownloadKind.Unsupported) throw new InvalidOperationException("RecompNite cannot install this kind of download.");

                    // an unpack is not cut off half-way; a cancel during it is honoured below, and undoes it
                    a.IsIndeterminate = true;
                    a.Text = "Unpacking " + ProjectName(app) + "…";
                    place.Place(host.Installer, kind, download.FilePath, ProgramResolver.CatalogTopFolders(app), DateTime.Now);
                    folder = target;
                }, new GlobalProgressOptions("Downloading " + ProjectName(app) + "…", true));

                // only the player's Cancel is silent; a timeout also surfaces as a cancellation
                if (result.Canceled) return Undo();
                if (result.Error != null)
                {
                    _logger.Error(result.Error, "Install of " + gameName + " failed.");
                    TellFailure(host, app, gameName, "Could not install " + gameName + ". ", result.Error);
                    return Undo();
                }

                if (kind == DownloadKind.Installer)
                {
                    folder = RunInstaller(dialogs, app, download.FilePath, gameName);
                    if (folder == null) return null;
                }

                var program = (kind == DownloadKind.SingleProgram ? Path.GetFileName(download.FilePath) : null)
                    ?? ProgramResolver.Resolve(app, folder)
                    ?? AskForProgram(dialogs, folder, app, gameName);
                if (program == null) return kind == DownloadKind.Installer ? null : Undo();

                var record = new InstallRecord { AppId = app.Id, Folder = folder, Tag = release.TagName, Program = program, Kind = kind,
                    Checked = download.Checked, UnscannedAccepted = ScanPolicy.Unvetted(app), Located = kind != DownloadKind.Installer && place.HeldFiles,
                    Root = kind == DownloadKind.Installer ? null : root };
                host.Installs.Put(record);
                host.Saves.OfferRestore(entry.GameId, gameName, record);
                ShowInstalled(dialogs, app, release.TagName, download, folder, gameName, LaunchPlanner.Plan(app, record).NeedsGameFile);
                return record;
            }
            finally
            {
                if (download != null) TryDeleteFolder(Path.GetDirectoryName(download.FilePath));
            }

            InstallRecord Undo()
            {
                try
                {
                    var kept = place.Undo(root);
                    if (kept != null) _logger.Warn("Files the install into " + target + " replaced could not all be put back; their copies stay in " + kept + ".");
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    _logger.Warn(ex, "Could not undo the install into " + target + ".");
                }
                return null;
            }
        }

        // "Locate existing install…": a folder installed before RecompNite, accepted only when the project's program is inside;
        // when the catalog names none there, the player picks it, as after an install. Returns the record; null when the player stopped.
        public static InstallRecord Locate(PortHost host, LibraryEntry entry, RlApp app, string gameName)
        {
            var folder = host.Dialogs.SelectFolder();
            if (string.IsNullOrEmpty(folder)) return null;
            folder = Path.GetFullPath(folder);

            var program = ProgramResolver.Resolve(app, folder) ?? AskForProgram(host.Dialogs, folder, app, gameName);
            if (program == null) return null;

            var curatedKind = entry.IsCurated && app.Id == entry.DefaultProjectId ? entry.Curated?.Kind : null;
            var record = new InstallRecord
            {
                AppId = app.Id, Folder = folder, Program = program, Located = true,
                Kind = DownloadKindResolver.Resolve(app, Installability.Windows(app.Assets), curatedKind)
            };
            host.Installs.Put(record);
            return record;
        }

        // the folder the project goes under: the setting's, or one the player picks; null when they cancel
        private static string ChooseRoot(IDialogsFactory dialogs, RlApp app, string root, string gameName)
        {
            var here = new MessageBoxOption("Install here", true);
            var other = new MessageBoxOption("Choose folder…");
            var choice = dialogs.ShowMessage("Install " + ProjectName(app) + " in " + Path.Combine(root, app.Id) + "?", gameName,
                MessageBoxImage.Question, new List<MessageBoxOption> { here, other, new MessageBoxOption("Cancel", false, true) });
            if (choice == here) return root;
            if (choice != other) return null;
            var picked = dialogs.SelectFolder(root);
            return string.IsNullOrEmpty(picked) ? null : Path.GetFullPath(picked);
        }

        private static void ShowInstalled(IDialogsFactory dialogs, RlApp app, string tag, InstallResult download, string folder, string gameName, bool needsGame)
        {
            var open = new MessageBoxOption("Open folder");
            var choice = dialogs.ShowMessage("Installed " + ProjectName(app) + " " + tag + " in " + folder + ".\n\n"
                + (download.Checked ? "Checksum matches RecompLauncher's."
                    : download.MatchedGitHub ? "The download matches GitHub's checksum." : "No checksum to compare.") + "\n\n"
                // every port finds the player's game its own way: RecompNite hands it over only when the port's launch needs it
                + (GameInput.BringsItsOwnGame(app) ? "Press Play to start it."
                    : (needsGame
                        ? "Press Play and choose your copy of the game when asked."
                        : "Start the port once from its folder and load your game in it. Every port does this differently, so check its instructions.")
                    + " After that, Playnite's Play button should launch the game normally."), gameName,
                MessageBoxImage.Information, new List<MessageBoxOption> { open, new MessageBoxOption("OK", true, true) });
            if (choice == open) OpenFolder(folder);
        }

        // through Explorer, never the shell: a path that turned out to be a program must not run
        internal static void OpenFolder(string folder)
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = false })?.Dispose(); }
            catch (Exception ex) when (ex is Win32Exception || ex is InvalidOperationException)
            {
                _logger.Warn(ex, "Could not open " + folder + ".");
            }
        }

        // false when the malware scan flagged the download and the player chose not to go on
        internal static bool ConfirmScan(IDialogsFactory dialogs, RlApp app, string gameName, string goOnText)
        {
            if (ScanPolicy.Evaluate(app) != ScanVerdict.Block) return true;
            var anyway = new MessageBoxOption(goOnText);
            var choice = dialogs.ShowMessage("The malware scan flagged the download for " + ProjectName(app) + ".", gameName,
                MessageBoxImage.Warning, new List<MessageBoxOption> { anyway, new MessageBoxOption("Cancel", true, true) });
            return choice == anyway;
        }

        // An update asks only when the player never agreed: an install they located, or a port RecompHaven listed at the
        // time and no longer does.
        public static bool ConfirmUnvettedUpdate(PortHost host, RlApp app, InstallRecord record, string gameName) =>
            record.UnscannedAccepted || ConfirmUnvetted(host, app, gameName, "Update anyway", "updating");

        // A community port neither site lists is installed only when the player says so after reading this
        internal static bool ConfirmUnvetted(PortHost host, RlApp app, string gameName, string goOnText = "Install anyway", string doing = "installing")
        {
            if (!ScanPolicy.Unvetted(app)) return true;
            var view = new MessageBoxOption("View on GitHub");
            var anyway = new MessageBoxOption(goOnText);
            var choice = host.Dialogs.ShowMessage(ProjectName(app) + " has not been scanned or tested by RecompNite.\n"
                + "It is not listed on RecompLauncher or RecompHaven.\nCheck the project yourself before " + doing + ".", gameName,
                MessageBoxImage.Warning, new List<MessageBoxOption> { view, anyway, new MessageBoxOption("Cancel", true, true) });
            if (choice == view) host.OpenUrl(SafeUrl.GitHubRepo(app.Repo));
            return choice == anyway;
        }

        // returns the folder the player confirms the installer used, or null
        internal static string RunInstaller(IDialogsFactory dialogs, RlApp app, string path, string gameName)
        {
            var exitCode = 0;
            var result = dialogs.ActivateGlobalProgress(async a =>
            {
                exitCode = await InstallerRunner.RunAsync(path).ConfigureAwait(false);
            }, new GlobalProgressOptions("Waiting for the " + ProjectName(app) + " installer to finish…", false));

            if (result.Error != null)
            {
                _logger.Error(result.Error, "Installer of " + gameName + " failed.");
                dialogs.ShowErrorMessage("Could not install " + gameName + ". " + PortInstaller.FailureReason(result.Error, app), gameName);
                return null;
            }
            if (!InstallerRunner.Succeeded(exitCode))
            {
                dialogs.ShowErrorMessage("The " + ProjectName(app) + " installer closed without finishing.", gameName);
                return null;
            }

            // the installer chose the folder, so the player confirms it; then_start, when given, proves it is the right one
            var expected = app.Boot?.Installer?.ThenStart;
            dialogs.ShowMessage("Choose the folder " + ProjectName(app) + " was installed to.", gameName);
            while (true)
            {
                var folder = dialogs.SelectFolder();
                if (string.IsNullOrEmpty(folder)) return null;
                folder = Path.GetFullPath(folder);
                if (string.IsNullOrWhiteSpace(expected) || ProgramResolver.Find(folder, expected) != null)
                    return folder;
                dialogs.ShowErrorMessage("That folder does not hold " + expected + ".", gameName);
            }
        }

        // the program must sit inside the folder; it is recorded relative to it
        internal static string AskForProgram(IDialogsFactory dialogs, string folder, RlApp app, string gameName)
        {
            dialogs.ShowMessage("Choose the program that starts " + ProjectName(app) + ".", gameName);
            while (true)
            {
                var file = dialogs.SelectFile("Program|*.exe");
                if (string.IsNullOrEmpty(file)) return null;
                var relative = InstallPaths.RelativeInside(folder, file);
                if (relative != null) return relative;
                dialogs.ShowErrorMessage("Choose a program inside " + folder + ".", gameName);
            }
        }

        // some projects' own servers refuse downloads from outside a browser, so a failure there offers the project's page
        internal static void TellFailure(PortHost host, RlApp app, string gameName, string lead, Exception error)
        {
            var text = lead + PortInstaller.FailureReason(error, app);
            if (!ScanPolicy.OnlyScannedVersion(app))
            {
                host.Dialogs.ShowErrorMessage(text, gameName);
                return;
            }
            var open = new MessageBoxOption("Open project page");
            var choice = host.Dialogs.ShowMessage(text, gameName, MessageBoxImage.Error, new List<MessageBoxOption> { open, new MessageBoxOption("OK", true, true) });
            if (choice == open) host.OpenUrl(RepoAddress.Parse(app.Repo).PageUrl);
        }

        internal static void TryDeleteFolder(string folder)
        {
            try { FolderRemover.Delete(folder); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _logger.Warn(ex, "Could not delete " + folder + ".");
            }
        }

        internal static string ProjectName(RlApp app) => string.IsNullOrWhiteSpace(app.Name) ? app.Id : app.Name;

        // reports on the calling thread; Playnite's progress setters marshal to the UI themselves
        internal class Reporter : IProgress<double>
        {
            private readonly Action<double> _report;
            public Reporter(Action<double> report) { _report = report; }
            public void Report(double value) => _report(value);
        }
    }
}

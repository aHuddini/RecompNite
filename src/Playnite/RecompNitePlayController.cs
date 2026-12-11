using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Playnite.SDK;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using RecompNite.Catalog;
using RecompNite.Install;
using RecompNite.Launch;
using RecompNite.UI;

namespace RecompNite.Playnite
{
    public class RecompNitePlayController : PlayController
    {
        private static readonly ILogger _logger = LogManager.GetLogger();

        private readonly PortHost _host;
        private bool _viaLauncher;

        public RecompNitePlayController(Game game, PortHost host) : base(game)
        {
            Name = "Play with RecompNite";
            _host = host;
        }

        // A launch that does not happen throws with a plain sentence. Playnite then shows it, drops the controller and
        // clears "starting" without running stop scripts or add-on stop events, which a Stopped event would.
        public override void Play(PlayActionArgs args)
        {
            Process process;
            try { process = Start(); }
            catch (Refused) { throw; }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not start " + Game.GameId + ".");
                throw new InvalidOperationException("Could not start " + Game.Name + ". " + ex.Message, ex);
            }

            InvokeOnStarted(new GameStartedEventArgs { StartedProcessId = process.Id });
            var clock = Stopwatch.StartNew();
            Task.Run(() =>
            {
                try { process.WaitForExit(); }
                catch (Exception ex) { _logger.Warn(ex, "Lost track of " + Game.GameId + "."); }
                process.Dispose();
                // RecompLauncher counts its own sessions; the sync when it writes its library brings that time over, once
                InvokeOnStopped(new GameStoppedEventArgs(_viaLauncher ? 0 : (ulong)clock.Elapsed.TotalSeconds));
            });
        }

        // null when RecompLauncher does not play this game: not its install, or not found (the port then starts directly)
        private Process StartWithLauncher(InstallRecord record)
        {
            var program = _host.LauncherProgram?.Invoke(record);
            if (program == null) return null;
            _viaLauncher = true;
            return Process.Start(ViaLauncher.StartInfo(program, record.AppId)) ?? throw new Refused("Windows did not start RecompLauncher.");
        }

        private Process Start()
        {
            var dialogs = _host.Dialogs;
            var entry = _host.FindEntry(Game.GameId);
            if (entry == null) return StartRecorded();

            var app = _host.CurrentProject(entry);
            var record = _host.Installs.Get(app.Id);
            if (record?.Folder == null) throw new Refused(Game.Name + " is not installed. Install it first.");
            var viaLauncher = StartWithLauncher(record);
            if (viaLauncher != null) return viaLauncher;

            var note = LaunchPlanner.FirstRunNote(app, record);
            if (note != null)
            {
                dialogs.ShowMessage(note, Game.Name);
                record.FirstRunNoteShown = true;
                _host.Installs.Put(record);
            }

            // the plugin's game-starting step asks first, where a cancel stops quietly; this covers a start that skipped it
            if (!EnsureGameFile(_host, Game.Name, app, record)) throw new Refused("No game file was chosen.");
            var plan = LaunchPlanner.Plan(app, record);
            if (plan.Refusal != null) throw new Refused(plan.Refusal);

            // setup steps write there too
            if (plan.Env.TryGetValue("RECOMPLAUNCHER_DATA", out var data)) Directory.CreateDirectory(data);

            if (plan.Prepare != null)
            {
                RunPrepare(plan.Prepare);
                record.PrepareDoneForTag = LaunchPlanner.PrepareDoneMark(app, record);
                _host.Installs.Put(record);
                plan = LaunchPlanner.Plan(app, record);
                if (plan.Refusal != null) throw new Refused(plan.Refusal);
            }

            return Process.Start(plan.ToStartInfo()) ?? throw new Refused("Windows did not start " + Game.Name + ".");
        }

        // a game the catalog no longer lists (or cannot be loaded now) plays from its install record alone
        private Process StartRecorded()
        {
            var appId = _host.Installs.SelectedProject(Game.GameId);
            var record = appId == null ? null : _host.Installs.Get(appId);
            if (record?.Folder == null) throw new Refused("RecompNite cannot find " + Game.Name + " in the catalog right now.");
            var viaLauncher = StartWithLauncher(record);
            if (viaLauncher != null) return viaLauncher;

            var plan = LaunchPlanner.PlanRecorded(record, Game.Name);
            if (plan.Refusal != null) throw new Refused(plan.Refusal);
            return Process.Start(plan.ToStartInfo()) ?? throw new Refused("Windows did not start " + Game.Name + ".");
        }

        // returns when the setup step has finished; throws when cancelled or failed
        private void RunPrepare(PreparePlan prepare)
        {
            var label = string.IsNullOrWhiteSpace(prepare.Label) ? "Setting up" : prepare.Label.Trim();
            PrepareResult result = null;
            var run = _host.Dialogs.ActivateGlobalProgress(async a =>
            {
                a.Text = label + "…";
                a.IsIndeterminate = true;
                var progress = new Reporter(p =>
                {
                    if (p.Fraction.HasValue)
                    {
                        a.IsIndeterminate = false;
                        a.ProgressMaxValue = 100;
                        a.CurrentProgressValue = p.Fraction.Value * 100;
                    }
                    if (!string.IsNullOrEmpty(p.Text)) a.Text = label + ": " + p.Text;
                });
                result = await PrepareRunner.RunAsync(prepare, progress, a.CancelToken).ConfigureAwait(false);
            }, new GlobalProgressOptions("Setting up " + Game.Name + "…", true));

            if (run.Canceled || run.Error is OperationCanceledException) throw new Refused("Setup was cancelled.");
            if (run.Error != null)
            {
                _logger.Error(run.Error, "Setup of " + Game.GameId + " failed.");
                throw new Refused("Could not set up " + Game.Name + ". " + run.Error.Message);
            }

            if (result.TimedOut || result.ExitCode != 0)
            {
                var what = result.TimedOut ? "took too long and was stopped" : "failed (exit code " + result.ExitCode + ")";
                var last = string.IsNullOrWhiteSpace(result.LastLines) ? "" : "\n\n" + result.LastLines;
                throw new Refused("Setting up " + Game.Name + " " + what + ". It stays installed; Play tries again." + last);
            }
        }

        // Asks for the player's own game file when the port needs one and none is recorded; a recorded one that has since
        // moved or been deleted is asked for again, and the setup that read it runs again. False when the player cancelled.
        public static bool EnsureGameFile(PortHost host, string gameName, RlApp app, InstallRecord record)
        {
            // RecompLauncher asks for its games' files itself
            if (host.LauncherProgram?.Invoke(record) != null) return true;
            if (!string.IsNullOrEmpty(record.GameFilePath) && !GameInput.Matches(app.Launcher?.Game?.Kind, record.GameFilePath))
            {
                LaunchPlanner.SetGameFile(app, record, null);
                host.Installs.Put(record);
            }

            var plan = LaunchPlanner.Plan(app, record);
            if (plan.Refusal != null || !plan.NeedsGameFile) return true;
            var path = GameFilePrompt.Ask(host.Dialogs, gameName, app.Launcher?.Game);
            if (path == null) return false;
            LaunchPlanner.SetGameFile(app, record, path);
            host.Installs.Put(record);
            return true;
        }

        // asks again for the player's own game file and records it
        public static void ChangeGameFile(PortHost host, string gameName, RlApp app)
        {
            var record = host.Installs.Get(app.Id);
            if (record == null)
            {
                host.Dialogs.ShowErrorMessage(gameName + " is not installed.", gameName);
                return;
            }

            var path = GameFilePrompt.Ask(host.Dialogs, gameName, app.Launcher?.Game);
            if (path == null) return;
            LaunchPlanner.SetGameFile(app, record, path);
            host.Installs.Put(record);
        }

        // a reason the game was not started, already worded for the player
        private sealed class Refused : Exception
        {
            public Refused(string message) : base(message) { }
        }

        // reports on the calling thread; Playnite's progress setters marshal to the UI themselves
        private class Reporter : IProgress<(double? Fraction, string Text)>
        {
            private readonly Action<(double? Fraction, string Text)> _report;
            public Reporter(Action<(double? Fraction, string Text)> report) { _report = report; }
            public void Report((double? Fraction, string Text) value) => _report(value);
        }
    }
}

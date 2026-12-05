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

        public RecompNitePlayController(Game game, PortHost host) : base(game)
        {
            Name = "Play with RecompNite";
            _host = host;
        }

        public override void Play(PlayActionArgs args)
        {
            Process process = null;
            try { process = Start(); }
            catch (Exception ex)
            {
                _logger.Error(ex, "Could not start " + Game.GameId + ".");
                _host.Dialogs.ShowErrorMessage("Could not start " + Game.Name + ". " + ex.Message, Game.Name);
            }

            // nothing started: tell Playnite the game is not running, so the Play button comes back
            if (process == null)
            {
                InvokeOnStopped(new GameStoppedEventArgs(0));
                return;
            }

            InvokeOnStarted(new GameStartedEventArgs { StartedProcessId = process.Id });
            var clock = Stopwatch.StartNew();
            Task.Run(() =>
            {
                try { process.WaitForExit(); }
                catch (Exception ex) { _logger.Warn(ex, "Lost track of " + Game.GameId + "."); }
                process.Dispose();
                InvokeOnStopped(new GameStoppedEventArgs((ulong)clock.Elapsed.TotalSeconds));
            });
        }

        // the started port, or null when the player cancelled or something was wrong (the reason already shown)
        private Process Start()
        {
            var dialogs = _host.Dialogs;
            var entry = _host.FindEntry(Game.GameId);
            if (entry == null)
            {
                dialogs.ShowErrorMessage("RecompNite cannot find " + Game.Name + " in the catalog right now.", Game.Name);
                return null;
            }

            var app = _host.CurrentProject(entry);
            var record = _host.Installs.Get(app.Id);
            if (record?.Folder == null)
            {
                dialogs.ShowErrorMessage(Game.Name + " is not installed. Install it first.", Game.Name);
                return null;
            }

            var note = LaunchPlanner.FirstRunNote(app, record);
            if (note != null)
            {
                dialogs.ShowMessage(note, Game.Name);
                record.FirstRunNoteShown = true;
                _host.Installs.Put(record);
            }

            // a game file that has since moved or been deleted is asked for again
            var gameKind = app.Launcher?.Game?.Kind;
            if (!string.IsNullOrEmpty(record.GameFilePath) && !GameInput.Matches(gameKind, record.GameFilePath))
            {
                record.GameFilePath = null;
                _host.Installs.Put(record);
            }

            var plan = LaunchPlanner.Plan(app, record);
            if (plan.Refusal == null && plan.NeedsGameFile)
            {
                var path = GameFilePrompt.Ask(dialogs, Game.Name, app.Launcher?.Game);
                if (path == null) return null;
                record.GameFilePath = path;
                _host.Installs.Put(record);
                plan = LaunchPlanner.Plan(app, record);
            }

            if (plan.Refusal == null && plan.Prepare != null)
            {
                if (!RunPrepare(plan.Prepare)) return null;
                record.PrepareDoneForTag = LaunchPlanner.PrepareDoneMark(record);
                _host.Installs.Put(record);
                plan = LaunchPlanner.Plan(app, record);
            }

            if (plan.Refusal != null)
            {
                dialogs.ShowErrorMessage(plan.Refusal, Game.Name);
                return null;
            }

            if (plan.Env.TryGetValue("RECOMPLAUNCHER_DATA", out var data)) Directory.CreateDirectory(data);
            return Process.Start(plan.ToStartInfo());
        }

        // true when the setup step finished; false when cancelled or failed, the reason shown
        private bool RunPrepare(PreparePlan prepare)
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

            if (run.Canceled || run.Error is OperationCanceledException) return false;
            if (run.Error != null)
            {
                _logger.Error(run.Error, "Setup of " + Game.GameId + " failed.");
                _host.Dialogs.ShowErrorMessage("Could not set up " + Game.Name + ". " + run.Error.Message, Game.Name);
                return false;
            }

            if (result.TimedOut || result.ExitCode != 0)
            {
                var what = result.TimedOut ? "took too long and was stopped" : "failed (exit code " + result.ExitCode + ")";
                var last = string.IsNullOrWhiteSpace(result.LastLines) ? "" : "\n\n" + result.LastLines;
                _host.Dialogs.ShowErrorMessage("Setting up " + Game.Name + " " + what + ". It stays installed; Play tries again." + last, Game.Name);
                return false;
            }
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
            record.GameFilePath = path;
            host.Installs.Put(record);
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

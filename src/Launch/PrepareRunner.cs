using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace RecompNite.Launch
{
    public class PrepareResult
    {
        public int ExitCode { get; set; }
        public bool TimedOut { get; set; }
        // the last lines the step printed, for the player when it fails
        public string LastLines { get; set; }
    }

    // runs a port's one-time setup step with no window and reports its "progress <0-1> <text>" lines
    public static class PrepareRunner
    {
        // Tuning
        // a setup step that prints nothing for this long is taken to be stuck
        private static readonly TimeSpan InactivityLimit = TimeSpan.FromHours(1);
        // how often to look at cancel, timeout and inactivity; short enough that Cancel feels immediate
        private const int PollMs = 200;
        // enough context to see why a step failed without filling the error dialog
        private const int KeptLines = 20;
        // how long to wait for the last output once the process is gone; a helper still holding the pipes open is not waited for
        private const int DrainMs = 1000;
        // taskkill is slow on a big tree, and gives up silently if cut short
        private const int KillMs = 5000;

        private static readonly Regex ProgressLine = new Regex(@"^progress\s+(\d*\.?\d+)\s*(.*)$", RegexOptions.IgnoreCase);

        public static async Task<PrepareResult> RunAsync(PreparePlan plan, IProgress<(double? Fraction, string Text)> progress, CancellationToken ct)
        {
            var info = plan.ToStartInfo();
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            info.StandardErrorEncoding = Encoding.UTF8;

            var lines = new Queue<string>();
            var sinceOutput = Stopwatch.StartNew();
            void OnLine(string line)
            {
                if (line == null) return;
                lock (lines)
                {
                    lines.Enqueue(line);
                    while (lines.Count > KeptLines) lines.Dequeue();
                    sinceOutput.Restart();
                }
                var m = ProgressLine.Match(line.Trim());
                if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var fraction))
                    progress?.Report((Math.Min(1, Math.Max(0, fraction)), m.Groups[2].Value.Trim()));
            }

            using (var process = new Process { StartInfo = info })
            using (var job = ProcessJob.TryCreate())
            {
                process.OutputDataReceived += (s, e) => OnLine(e.Data);
                process.ErrorDataReceived += (s, e) => OnLine(e.Data);
                process.Start();
                var jobbed = job != null && job.TryAssign(process);
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                var total = Stopwatch.StartNew();
                var timedOut = false;
                var cancelled = false;
                // the process itself is watched, not its output: a helper that keeps the pipes open must not make a finished step look stuck
                while (!process.HasExited)
                {
                    await Task.Delay(PollMs).ConfigureAwait(false);
                    if (process.HasExited) break;
                    cancelled = ct.IsCancellationRequested;
                    timedOut = (plan.Timeout.HasValue && total.Elapsed > plan.Timeout.Value) || sinceOutput.Elapsed > InactivityLimit;
                    if (cancelled || timedOut)
                    {
                        if (jobbed) job.Terminate();
                        else KillTree(process);
                        process.WaitForExit(DrainMs);
                        break;
                    }
                }

                // what the step printed last may still be on its way; a helper holding the pipes open is not waited for
                var drained = Task.Run(() => { try { process.WaitForExit(); } catch (InvalidOperationException) { } });
                if (await Task.WhenAny(drained, Task.Delay(DrainMs)).ConfigureAwait(false) != drained)
                {
                    try { process.CancelOutputRead(); process.CancelErrorRead(); }
                    catch (InvalidOperationException) { }
                }

                if (cancelled) throw new OperationCanceledException(ct);
                // a step that finished leaves its helpers running; closing the job must not end them
                if (!timedOut && jobbed) job.Release();
                string last;
                lock (lines) last = string.Join("\n", lines);
                return new PrepareResult { ExitCode = timedOut ? -1 : process.ExitCode, TimedOut = timedOut, LastLines = last };
            }
        }

        // fallback when no job object is available: the step may have started helpers, and killing only the first would leave them running
        private static void KillTree(Process process)
        {
            try
            {
                using (var kill = Process.Start(new ProcessStartInfo("taskkill", "/PID " + process.Id + " /T /F") { UseShellExecute = false, CreateNoWindow = true }))
                    kill?.WaitForExit(KillMs);
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { }
            try { if (!process.HasExited) process.Kill(); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { }
        }
    }
}

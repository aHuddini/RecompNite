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
        // how long to wait for the output to drain once the process is gone
        private const int DrainMs = 5000;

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
            {
                process.OutputDataReceived += (s, e) => OnLine(e.Data);
                process.ErrorDataReceived += (s, e) => OnLine(e.Data);
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                // the parameterless wait also waits for the output to end
                var exited = Task.Run(() => process.WaitForExit());
                var total = Stopwatch.StartNew();
                var timedOut = false;
                var cancelled = false;
                while (!exited.IsCompleted)
                {
                    await Task.WhenAny(exited, Task.Delay(PollMs)).ConfigureAwait(false);
                    if (exited.IsCompleted) break;
                    cancelled = ct.IsCancellationRequested;
                    timedOut = (plan.Timeout.HasValue && total.Elapsed > plan.Timeout.Value) || sinceOutput.Elapsed > InactivityLimit;
                    if (cancelled || timedOut)
                    {
                        KillTree(process);
                        await Task.WhenAny(exited, Task.Delay(DrainMs)).ConfigureAwait(false);
                        break;
                    }
                }

                if (cancelled) throw new OperationCanceledException(ct);
                string last;
                lock (lines) last = string.Join("\n", lines);
                return new PrepareResult { ExitCode = timedOut ? -1 : process.ExitCode, TimedOut = timedOut, LastLines = last };
            }
        }

        // the step may have started helpers of its own; killing only the first would leave them running
        private static void KillTree(Process process)
        {
            try
            {
                using (var kill = Process.Start(new ProcessStartInfo("taskkill", "/PID " + process.Id + " /T /F") { UseShellExecute = false, CreateNoWindow = true }))
                    kill?.WaitForExit(DrainMs);
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { }
            try { if (!process.HasExited) process.Kill(); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { }
        }
    }
}

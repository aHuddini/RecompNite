using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using RecompNite.Catalog;
using RecompNite.Install;

namespace RecompNite.Launch
{
    public class LaunchPlan
    {
        public string Program { get; set; }
        public string Arguments { get; set; } = "";
        // the manifest's variables plus RECOMPLAUNCHER_DATA; the process starts from the current environment and these on top
        public Dictionary<string, string> Env { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string WorkingDir { get; set; }
        public bool NeedsGameFile { get; set; }
        public PreparePlan Prepare { get; set; }
        // a plain sentence when the launch must not go ahead
        public string Refusal { get; set; }

        public ProcessStartInfo ToStartInfo() => LaunchPlanner.StartInfo(Program, Arguments, Env, WorkingDir, false);
    }

    public class PreparePlan
    {
        public string Program { get; set; }
        public string Arguments { get; set; } = "";
        public Dictionary<string, string> Env { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string WorkingDir { get; set; }
        public string Label { get; set; }
        public TimeSpan? Timeout { get; set; }

        public ProcessStartInfo ToStartInfo() => LaunchPlanner.StartInfo(Program, Arguments, Env, WorkingDir, true);
    }

    // decides what to run for a port from its embedded manifest; touches the disk only to check that programs exist
    public static class LaunchPlanner
    {
        public static LaunchPlan Plan(RlApp app, InstallRecord rec)
        {
            var name = string.IsNullOrWhiteSpace(app?.Name) ? app?.Id : app.Name;
            var folder = rec.Folder;
            var plan = new LaunchPlan { WorkingDir = folder };

            var program = Combine(folder, rec.Program);
            if (program == null)
            {
                plan.Refusal = "RecompNite will not start " + name + ": its program is not inside the install folder.";
                return plan;
            }
            plan.Program = program;

            var manifest = app?.Launcher;
            if (manifest == null) return plan;

            var ctx = PlaceholderContext.For(folder, rec.GameFilePath ?? "");
            var noGameFile = string.IsNullOrEmpty(rec.GameFilePath);
            // a setup step that reads the game file is the player's to do in the port itself when RecompNite has no file
            var prepareDue = manifest.Prepare != null && rec.PrepareDoneForTag != PrepareDoneMark(app, rec)
                && !(noGameFile && (manifest.Prepare.Args ?? new List<string>()).Concat((manifest.Prepare.Env ?? new Dictionary<string, string>()).Values).Any(Placeholders.UsesGame));
            var start = manifest.Start;

            var startArgs = (start?.Args ?? new List<string>()).Select(a => (Template: a, Value: Placeholders.Resolve(a, ctx))).ToList();
            plan.Arguments = CommandLine.Join(startArgs.Select(a => a.Value));
            plan.Refusal = BatchRefusal(plan.Program, startArgs, name);
            AddEnv(plan.Env, start?.Env, ctx);
            plan.Env["RECOMPLAUNCHER_DATA"] = ctx.Data;

            // only a port whose every launch is handed the game file needs it from RecompNite
            var templates = (start?.Args ?? new List<string>()).Concat((start?.Env ?? new Dictionary<string, string>()).Values);
            plan.NeedsGameFile = noGameFile && templates.Any(Placeholders.UsesGame);

            if (prepareDue && plan.Refusal == null) PlanPrepare(plan, manifest.Prepare, folder, ctx, name);
            return plan;
        }

        // for a game the catalog no longer lists: the recorded program from its folder, with no arguments and no setup step
        public static LaunchPlan PlanRecorded(InstallRecord rec, string gameName)
        {
            var program = Combine(rec.Folder, rec.Program);
            if (program == null || !File.Exists(program))
                return new LaunchPlan { WorkingDir = rec.Folder, Refusal = "RecompNite cannot find the program of " + gameName + " (" + rec.Program + ") in " + rec.Folder + "." };
            return new LaunchPlan { Program = program, WorkingDir = rec.Folder };
        }

        // what a finished setup step records, so it runs again only when the manifest's setup version changes,
        // or for a different release when the manifest names no version
        public static string PrepareDoneMark(RlApp app, InstallRecord rec) =>
            string.IsNullOrWhiteSpace(app?.Launcher?.Prepare?.Version) ? rec.Tag ?? "" : "version:" + app.Launcher.Prepare.Version.Trim();

        // records the player's game file; a different file means the setup step has to run again when it reads the file
        public static void SetGameFile(RlApp app, InstallRecord rec, string path)
        {
            var changed = !string.Equals(rec.GameFilePath, path, StringComparison.OrdinalIgnoreCase);
            rec.GameFilePath = path;
            if (changed && PrepareUsesGameFile(app)) rec.PrepareDoneForTag = null;
        }

        public static bool PrepareUsesGameFile(RlApp app)
        {
            var p = app?.Launcher?.Prepare;
            return p != null && (p.Args ?? new List<string>()).Concat((p.Env ?? new Dictionary<string, string>()).Values).Any(Placeholders.UsesGame);
        }

        // for ports without a manifest, shown once on first Play; null when there is nothing to say
        public static string FirstRunNote(RlApp app, InstallRecord rec)
        {
            if (app?.Launcher != null || rec.FirstRunNoteShown) return null;
            var parts = new[] { app?.Boot?.Files?.What, app?.Boot?.PlayerNote }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToList();
            return parts.Count == 0 ? null : string.Join("\n\n", parts);
        }

        // cmd.exe re-reads the arguments of a .bat or .cmd, so a character it treats as syntax would run as a command,
        // and "%" cannot be escaped reliably; such an argument is refused rather than passed on
        internal static string BatchRefusal(string program, IEnumerable<(string Template, string Value)> args, string name)
        {
            var ext = Path.GetExtension(program ?? "");
            if (!string.Equals(ext, ".bat", StringComparison.OrdinalIgnoreCase) && !string.Equals(ext, ".cmd", StringComparison.OrdinalIgnoreCase)) return null;
            foreach (var arg in args)
            {
                var bad = arg.Value.IndexOfAny(BatchSyntax);
                if (bad < 0) continue;
                var c = arg.Value[bad];
                var shown = c == '\r' || c == '\n' ? "a line break" : "the character " + c;
                var source = Placeholders.UsesGame(arg.Template) ? "the game file path" : "the argument " + arg.Value;
                return "RecompNite will not start " + name + ": " + source + " contains " + shown + ", which a " + ext.ToLowerInvariant()
                    + " program would read as a command. Rename it or move it.";
            }
            return null;
        }

        private static readonly char[] BatchSyntax = { '&', '|', '<', '>', '^', '%', '!', '"', '\r', '\n' };

        internal static ProcessStartInfo StartInfo(string program, string arguments, Dictionary<string, string> env, string workingDir, bool noWindow)
        {
            // with UseShellExecute off the variables start as the current process's own
            var info = new ProcessStartInfo(program, arguments)
            {
                UseShellExecute = false,
                WorkingDirectory = workingDir,
                // setup has no window of its own; a port may be a console program the player needs to see
                CreateNoWindow = noWindow
            };
            foreach (var pair in env) info.EnvironmentVariables[pair.Key] = pair.Value;
            return info;
        }

        private static void PlanPrepare(LaunchPlan plan, RlPrepare prepare, string folder, PlaceholderContext ctx, string name)
        {
            var candidates = (prepare.Program ?? new List<string>()).Select(p => Placeholders.Resolve(p, ctx)).ToList();
            var program = candidates.Select(c => Combine(folder, c)).FirstOrDefault(p => p != null && File.Exists(p));
            if (program == null)
            {
                plan.Refusal = "RecompNite will not run the setup step of " + name + ": its program is missing or not inside the install folder.";
                return;
            }

            var prepareArgs = (prepare.Args ?? new List<string>()).Select(a => (Template: a, Value: Placeholders.Resolve(a, ctx))).ToList();
            var refusal = BatchRefusal(program, prepareArgs, name);
            if (refusal != null)
            {
                plan.Refusal = refusal;
                return;
            }

            var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            AddEnv(env, prepare.Env, ctx);
            env["RECOMPLAUNCHER_DATA"] = ctx.Data;
            plan.Prepare = new PreparePlan
            {
                Program = program,
                Arguments = CommandLine.Join(prepareArgs.Select(a => a.Value)),
                Env = env,
                WorkingDir = folder,
                Label = prepare.Label,
                Timeout = prepare.Timeout > 0 ? TimeSpan.FromSeconds(prepare.Timeout.Value) : (TimeSpan?)null
            };
        }

        // a manifest program is only ever run from inside the install folder; no PATH lookup
        private static string Combine(string folder, string program)
        {
            if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(program)) return null;
            string full;
            try { full = Path.Combine(folder, program.Trim()); }
            catch (ArgumentException) { return null; }
            var relative = InstallPaths.RelativeInside(folder, full);
            return relative == null ? null : Path.Combine(folder, relative);
        }

        private static void AddEnv(Dictionary<string, string> target, Dictionary<string, string> source, PlaceholderContext ctx)
        {
            if (source == null) return;
            foreach (var pair in source)
            {
                if (string.IsNullOrEmpty(pair.Key) || pair.Key.Contains("=")) continue;
                target[pair.Key] = Placeholders.Resolve(pair.Value, ctx);
            }
        }
    }
}

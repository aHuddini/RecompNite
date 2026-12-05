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

        public ProcessStartInfo ToStartInfo() => LaunchPlanner.StartInfo(Program, Arguments, Env, WorkingDir);
    }

    public class PreparePlan
    {
        public string Program { get; set; }
        public string Arguments { get; set; } = "";
        public Dictionary<string, string> Env { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string WorkingDir { get; set; }
        public string Label { get; set; }
        public TimeSpan? Timeout { get; set; }

        public ProcessStartInfo ToStartInfo() => LaunchPlanner.StartInfo(Program, Arguments, Env, WorkingDir);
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
            var prepareDue = manifest.Prepare != null && rec.PrepareDoneForTag != PrepareDoneMark(rec);
            var start = manifest.Start;

            plan.Arguments = CommandLine.Join((start?.Args ?? new List<string>()).Select(a => Placeholders.Resolve(a, ctx)));
            AddEnv(plan.Env, start?.Env, ctx);
            plan.Env["RECOMPLAUNCHER_DATA"] = ctx.Data;

            var templates = (start?.Args ?? new List<string>()).Concat((start?.Env ?? new Dictionary<string, string>()).Values);
            if (prepareDue)
                templates = templates.Concat(manifest.Prepare.Args ?? new List<string>())
                    .Concat((manifest.Prepare.Env ?? new Dictionary<string, string>()).Values);
            plan.NeedsGameFile = string.IsNullOrEmpty(rec.GameFilePath) && templates.Any(Placeholders.UsesGame);

            if (prepareDue) PlanPrepare(plan, manifest.Prepare, folder, ctx, name);
            return plan;
        }

        // what a finished setup step records, so it runs again only for a different release
        public static string PrepareDoneMark(InstallRecord rec) => rec.Tag ?? "";

        // true when the port's manifest asks for the player's game file anywhere
        public static bool UsesGameFile(RlApp app)
        {
            var m = app?.Launcher;
            if (m == null) return false;
            return new[] { m.Start?.Args, m.Prepare?.Args }.Where(l => l != null).SelectMany(l => l)
                .Concat(new[] { m.Start?.Env, m.Prepare?.Env }.Where(d => d != null).SelectMany(d => d.Values))
                .Any(Placeholders.UsesGame);
        }

        // for ports without a manifest, shown once on first Play; null when there is nothing to say
        public static string FirstRunNote(RlApp app, InstallRecord rec)
        {
            if (app?.Launcher != null || rec.FirstRunNoteShown) return null;
            var parts = new[] { app?.Boot?.Files?.What, app?.Boot?.PlayerNote }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToList();
            return parts.Count == 0 ? null : string.Join("\n\n", parts);
        }

        internal static ProcessStartInfo StartInfo(string program, string arguments, Dictionary<string, string> env, string workingDir)
        {
            // with UseShellExecute off the variables start as the current process's own
            var info = new ProcessStartInfo(program, arguments)
            {
                UseShellExecute = false,
                WorkingDirectory = workingDir,
                CreateNoWindow = true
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

            var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            AddEnv(env, prepare.Env, ctx);
            env["RECOMPLAUNCHER_DATA"] = ctx.Data;
            plan.Prepare = new PreparePlan
            {
                Program = program,
                Arguments = CommandLine.Join((prepare.Args ?? new List<string>()).Select(a => Placeholders.Resolve(a, ctx))),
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

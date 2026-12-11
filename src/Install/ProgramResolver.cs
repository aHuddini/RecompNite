using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RecompNite.Catalog;

namespace RecompNite.Install
{
    public static class ProgramResolver
    {
        // the program path relative to folder: the first that exists of the manifest's programs, then boot.start,
        // then the installer's then_start, then a guess from the folder itself; null when none does, and the caller asks the player once
        public static string Resolve(RlApp app, string folder)
        {
            var candidates = (app?.Launcher?.Start?.Program ?? new List<string>())
                .Concat(new[] { app?.Boot?.Start, app?.Boot?.Installer?.ThenStart });
            return candidates.Select(c => Find(folder, c)).FirstOrDefault(r => r != null) ?? Guess(app, folder);
        }

        // About half the ports name no program. A top-level .exe named after the port (ccleste.exe for ccleste) is it;
        // so is a lone top-level .exe. Anything less certain is left to the player.
        private static string Guess(RlApp app, string folder)
        {
            string[] exes;
            try { exes = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.exe", SearchOption.TopDirectoryOnly) : new string[0]; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; }

            var names = new[] { app?.Id, app?.Repo?.Split('/').LastOrDefault(), app?.Name }.Select(Key).Where(k => k.Length > 0).ToList();
            var named = exes.Where(e => names.Contains(Key(Path.GetFileNameWithoutExtension(e)))).ToList();
            var pick = named.Count == 1 ? named[0] : exes.Length == 1 ? exes[0] : null;
            return pick == null ? null : Path.GetFileName(pick);
        }

        private static string Key(string s) => new string((s ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        // The first folder of every install-relative path the catalog gives for the app. RecompLauncher writes these
        // against the archive as unpacked, so an archive's single top folder named here is part of the layout, not a wrapper.
        public static ISet<string> CatalogTopFolders(RlApp app)
        {
            var none = new List<string>();
            var m = app?.Launcher;
            var tops = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var paths = (m?.Start?.Program ?? none).Concat(m?.Prepare?.Program ?? none)
                .Concat(new[] { app?.Boot?.Start, app?.Boot?.Installer?.ThenStart, m?.Game?.CheckFile });
            foreach (var path in paths)
            {
                var segments = Segments(InstallPrefix.Replace(path ?? "", ""));
                // a lone name is a file at the root
                if (segments.Length > 1) tops.Add(segments[0]);
            }

            var templates = (m?.Start?.Args ?? none).Concat(m?.Prepare?.Args ?? none).Concat(m?.Saves ?? none)
                .Concat((m?.Start?.Env ?? new Dictionary<string, string>()).Values)
                .Concat((m?.Prepare?.Env ?? new Dictionary<string, string>()).Values);
            foreach (var template in templates)
                foreach (Match match in InstallPath.Matches(template ?? ""))
                {
                    var segments = Segments(match.Groups[1].Value);
                    if (segments.Length > 0) tops.Add(segments[0]);
                }
            return tops;
        }

        private static readonly Regex InstallPrefix = new Regex(@"^\s*\{install\}", RegexOptions.IgnoreCase);
        private static readonly Regex InstallPath = new Regex(@"\{install\}([^""]*)", RegexOptions.IgnoreCase);

        private static string[] Segments(string path) =>
            path.Replace('\\', '/').Split('/').Select(s => s.Trim()).Where(s => s.Length > 0 && s != ".").ToArray();

        // one catalog-given path, relative to folder, when it names a file that exists inside it
        public static string Find(string folder, string candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate)) return null;
            string relative;
            try { relative = InstallPaths.RelativeInside(folder, Path.Combine(folder, candidate.Trim().Replace('/', Path.DirectorySeparatorChar))); }
            catch (ArgumentException) { return null; }
            return relative != null && File.Exists(Path.Combine(folder, relative)) ? relative : null;
        }
    }
}

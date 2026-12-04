using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RecompNite.Catalog;

namespace RecompNite.Install
{
    public static class ProgramResolver
    {
        // the program path relative to folder: the first that exists of the manifest's programs, then boot.start,
        // then the installer's then_start; null when none does, and the caller asks the player once
        public static string Resolve(RlApp app, string folder)
        {
            var candidates = (app?.Launcher?.Start?.Program ?? new List<string>())
                .Concat(new[] { app?.Boot?.Start, app?.Boot?.Installer?.ThenStart });
            return candidates.Select(c => Find(folder, c)).FirstOrDefault(r => r != null);
        }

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

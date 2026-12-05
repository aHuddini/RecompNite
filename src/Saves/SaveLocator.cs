using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RecompNite.Catalog;
using RecompNite.Curated;
using RecompNite.Install;
using RecompNite.Launch;

namespace RecompNite.Saves
{
    // where a port keeps its saves: pure decisions over catalog patterns, which come from a remote list and are not trusted
    public static class SaveLocator
    {
        // stands in for "*" while a path is normalised; a private-use character no path holds
        private const char Star = '';

        // curated override, else the port's manifest
        public static IReadOnlyList<string> Patterns(RlApp app, CuratedEntry curated)
        {
            if (curated?.Saves != null && curated.Saves.Count > 0) return curated.Saves;
            return app?.Launcher?.Saves ?? new List<string>();
        }

        // Placeholders resolved as Play does. A path is kept only when strictly inside the install folder, Documents,
        // AppData or the user's home: a bare base, a drive root or anything elsewhere is dropped. "*" only in the last segment.
        public static IReadOnlyList<string> Resolve(IEnumerable<string> patterns, PlaceholderContext ctx)
        {
            var kept = new List<string>();
            foreach (var pattern in patterns ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(pattern)) continue;
                if (Placeholders.UsesGame(pattern) && string.IsNullOrWhiteSpace(ctx.Game)) continue;
                var resolved = Placeholders.Resolve(pattern, ctx);
                if (resolved.IndexOfAny(new[] { '{', '}' }) >= 0) continue;

                // Windows refuses "*" in a path it is asked to normalise, so it is swapped out while that happens
                var masked = InstallPaths.Full(resolved.Replace('*', Star));
                if (masked == null || !StarOnlyInLastSegment(masked)) continue;
                var bases = Bases(ctx).ToList();
                if (bases.Any(b => Same(b, masked)) || !bases.Any(b => InstallPaths.RelativeInside(b, masked) != null)) continue;

                var full = masked.TrimEnd(Path.DirectorySeparatorChar).Replace(Star, '*');
                if (!kept.Contains(full, StringComparer.OrdinalIgnoreCase)) kept.Add(full);
            }
            return kept;
        }

        // the catalog's paths, else the folder the player picked; empty when nothing is known
        public static IReadOnlyList<string> Locate(RlApp app, CuratedEntry curated, string pickedFolder, PlaceholderContext ctx)
        {
            var resolved = Resolve(Patterns(app, curated), ctx);
            if (resolved.Count > 0) return resolved;
            if (string.IsNullOrWhiteSpace(pickedFolder) || CheckPickedFolder(pickedFolder, ctx) != null) return new List<string>();
            return new List<string> { InstallPaths.Full(pickedFolder).TrimEnd(Path.DirectorySeparatorChar) };
        }

        // a plain sentence when the folder is not one to back up, else null
        public static string CheckPickedFolder(string folder, PlaceholderContext ctx)
        {
            var full = InstallPaths.Full(folder);
            if (full == null) return "Choose a folder on this PC.";
            full = full.TrimEnd(Path.DirectorySeparatorChar);
            var root = (Path.GetPathRoot(full) ?? "").TrimEnd(Path.DirectorySeparatorChar);
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase) || Bases(ctx).Any(b => Same(b, full)))
                return "That folder is too broad to back up. Choose the folder the game keeps its saves in.";
            return null;
        }

        // the files and folders a resolved path stands for; a "*" in the last segment matches what is there now
        public static IEnumerable<string> Expand(string resolved)
        {
            if (resolved.IndexOf('*') < 0) return new[] { resolved };
            var cut = resolved.LastIndexOf(Path.DirectorySeparatorChar);
            var parent = resolved.Substring(0, cut);
            if (!Directory.Exists(parent)) return new string[0];
            return new DirectoryInfo(parent).EnumerateFileSystemInfos(resolved.Substring(cut + 1)).Select(i => i.FullName).ToList();
        }

        // true when the path is a resolved path, inside one, or (for "*") an entry it matches or lies inside
        public static bool Covers(IEnumerable<string> resolved, string path)
        {
            var full = InstallPaths.Full(path);
            if (full == null) return false;
            foreach (var spec in resolved)
            {
                if (spec.IndexOf('*') < 0)
                {
                    if (Same(spec, full) || InstallPaths.RelativeInside(spec, full) != null) return true;
                    continue;
                }

                var cut = spec.LastIndexOf(Path.DirectorySeparatorChar);
                var parent = spec.Substring(0, cut);
                var mask = new Regex("^" + Regex.Escape(spec.Substring(cut + 1)).Replace(@"\*", ".*") + "$", RegexOptions.IgnoreCase);
                for (var entry = full.TrimEnd(Path.DirectorySeparatorChar); entry != null; entry = Path.GetDirectoryName(entry))
                    if (Same(Path.GetDirectoryName(entry) ?? "", parent) && mask.IsMatch(Path.GetFileName(entry))) return true;
            }
            return false;
        }

        private static IEnumerable<string> Bases(PlaceholderContext c) =>
            new[] { c.Install, c.Documents, c.AppData, c.Config, c.Local, c.Home }.Where(b => !string.IsNullOrWhiteSpace(b));

        private static bool Same(string a, string b) =>
            string.Equals(a.TrimEnd(Path.DirectorySeparatorChar), b.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

        // a last segment that is nothing but wildcards would take a whole folder
        private static bool StarOnlyInLastSegment(string masked)
        {
            var cut = masked.LastIndexOf(Path.DirectorySeparatorChar);
            var first = masked.IndexOf(Star);
            return first < 0 || (first > cut && masked.Substring(cut + 1).Trim(Star).Length > 0);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RecompNite.Catalog;
using RecompNite.Common;
using RecompNite.Curated;
using RecompNite.Install;
using RecompNite.Launch;

namespace RecompNite.Saves
{
    // where a port keeps its saves: pure decisions over catalog patterns, which come from a remote list and are not trusted
    public static class SaveLocator
    {
        // stands in for "*" while a path is normalised; a private-use character no path holds
        private const char Star = '\uE000';

        // folders straight under Documents, AppData or the home folder that hold other programs' data, never a game's saves
        private static readonly string[] OffLimits = { "Microsoft", ".ssh", ".gnupg" };

        // curated override, else the port's manifest
        public static IReadOnlyList<string> Patterns(RlApp app, CuratedEntry curated)
        {
            if (curated?.Saves != null && curated.Saves.Count > 0) return curated.Saves;
            return app?.Launcher?.Saves ?? new List<string>();
        }

        // Placeholders resolved as Play does, then kept only when the path is strictly inside the install folder,
        // Documents, AppData or the user's home and is not any of these: a base or something that holds one (a drive root,
        // the install root, the AppData folder), anything in or around the backups, another project's folder, the first
        // folder under Documents/AppData/home when it is a wildcard or another program's (Microsoft, .ssh, .gnupg).
        // "*" only in the last segment, and that segment is more than "*" and dots. installRoot is the folder holding every project.
        public static IReadOnlyList<string> Resolve(IEnumerable<string> patterns, PlaceholderContext ctx, string installRoot)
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
                if (masked == null || !StarOnlyInLastSegment(masked) || !Allowed(masked, ctx, installRoot)) continue;

                var full = masked.TrimEnd(Path.DirectorySeparatorChar).Replace(Star, '*');
                if (!kept.Contains(full, StringComparer.OrdinalIgnoreCase)) kept.Add(full);
            }
            return kept;
        }

        // the catalog's paths, else the folder the player picked; empty when nothing is known
        public static IReadOnlyList<string> Locate(RlApp app, CuratedEntry curated, string pickedFolder, PlaceholderContext ctx, string installRoot)
        {
            var resolved = Resolve(Patterns(app, curated), ctx, installRoot);
            if (resolved.Count > 0) return resolved;
            if (string.IsNullOrWhiteSpace(pickedFolder) || CheckPickedFolder(pickedFolder, ctx, installRoot) != null) return new List<string>();
            return new List<string> { InstallPaths.Full(pickedFolder).TrimEnd(Path.DirectorySeparatorChar) };
        }

        // a plain sentence when the folder is not one to back up, else null
        public static string CheckPickedFolder(string folder, PlaceholderContext ctx, string installRoot)
        {
            var full = InstallPaths.Full(folder);
            if (full == null) return "Choose a folder on this PC.";
            full = full.TrimEnd(Path.DirectorySeparatorChar);
            var root = (Path.GetPathRoot(full) ?? "").TrimEnd(Path.DirectorySeparatorChar);
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase) || IsBaseOrHoldsOne(full, ctx, installRoot) || IsInOrAroundBackups(full, installRoot)
                || IsInOtherProject(full, ctx, installRoot))
                return "That folder is too broad to back up. Choose the folder the game keeps its saves in.";
            return null;
        }

        // the files and folders a resolved path stands for; a "*" in the last segment matches what is there now,
        // by the same rule Covers uses, so what is backed up can be restored
        public static IEnumerable<string> Expand(string resolved)
        {
            if (resolved.IndexOf('*') < 0) return new[] { resolved };
            var cut = resolved.LastIndexOf(Path.DirectorySeparatorChar);
            var parent = resolved.Substring(0, cut);
            if (!Directory.Exists(parent)) return new string[0];
            var mask = Mask(resolved.Substring(cut + 1));
            return new DirectoryInfo(parent).EnumerateFileSystemInfos(resolved.Substring(cut + 1)).Where(i => mask.IsMatch(i.Name)).Select(i => i.FullName).ToList();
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
                var mask = Mask(spec.Substring(cut + 1));
                for (var entry = full.TrimEnd(Path.DirectorySeparatorChar); entry != null; entry = Path.GetDirectoryName(entry))
                    if (Same(Path.GetDirectoryName(entry) ?? "", parent) && mask.IsMatch(Path.GetFileName(entry))) return true;
            }
            return false;
        }

        // the folders a path may sit directly inside: the install folder, Documents, AppData and the home folder
        public static IEnumerable<string> Bases(PlaceholderContext c) =>
            new[] { c.Install, c.Documents, c.AppData, c.Config, c.Local, c.Home }.Where(b => !string.IsNullOrWhiteSpace(b));

        private static Regex Mask(string lastSegment) =>
            new Regex("^" + Regex.Escape(lastSegment).Replace(@"\*", ".*") + "$", RegexOptions.IgnoreCase);

        private static bool Allowed(string masked, PlaceholderContext ctx, string installRoot)
        {
            var bases = Bases(ctx).ToList();
            if (!bases.Any(b => InstallPaths.RelativeInside(b, masked) != null)) return false;
            if (IsBaseOrHoldsOne(masked, ctx, installRoot) || IsInOrAroundBackups(masked, installRoot)) return false;

            if (IsInOtherProject(masked, ctx, installRoot)) return false;
            if (!string.IsNullOrWhiteSpace(ctx.Install) && InstallPaths.RelativeInside(ctx.Install, masked) != null) return true;

            foreach (var b in bases.Where(b => !Same(b, ctx.Install ?? "")))
            {
                var below = InstallPaths.RelativeInside(b, masked);
                if (below == null) continue;
                var first = below.Split(Path.DirectorySeparatorChar)[0];
                if (first.IndexOf(Star) >= 0 || OffLimits.Contains(first, StringComparer.OrdinalIgnoreCase)) return false;
            }
            return true;
        }

        // The install root holds every project; a path under it is only this project's to read when it is inside the
        // project's own folder, and that folder is itself inside the root (a located folder that holds the root is not).
        private static bool IsInOtherProject(string path, PlaceholderContext ctx, string installRoot)
        {
            if (string.IsNullOrWhiteSpace(installRoot) || InstallPaths.RelativeInside(installRoot, path) == null) return false;
            var own = !string.IsNullOrWhiteSpace(ctx.Install) && InstallPaths.RelativeInside(installRoot, ctx.Install) != null
                && InstallPaths.RelativeInside(ctx.Install, path) != null;
            return !own;
        }

        // equal to a base or to the install root, or a folder that has one inside it (C:\, C:\Users, the AppData folder)
        private static bool IsBaseOrHoldsOne(string path, PlaceholderContext ctx, string installRoot)
        {
            var bases = Bases(ctx).ToList();
            if (!string.IsNullOrWhiteSpace(installRoot)) bases.Add(installRoot);
            return bases.Any(b => Same(b, path) || InstallPaths.RelativeInside(path, b) != null);
        }

        private static bool IsInOrAroundBackups(string path, string installRoot)
        {
            if (string.IsNullOrWhiteSpace(installRoot)) return false;
            var backups = Path.Combine(installRoot, Constants.SavesFolder);
            return Same(backups, path) || InstallPaths.RelativeInside(backups, path) != null || InstallPaths.RelativeInside(path, backups) != null;
        }

        private static bool Same(string a, string b) =>
            string.Equals(a.TrimEnd(Path.DirectorySeparatorChar), b.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);

        // a last segment that is nothing but "*" and dots would take a whole folder
        private static bool StarOnlyInLastSegment(string masked)
        {
            var cut = masked.LastIndexOf(Path.DirectorySeparatorChar);
            var first = masked.IndexOf(Star);
            return first < 0 || (first > cut && masked.Substring(cut + 1).Trim(Star, '.').Length > 0);
        }
    }
}

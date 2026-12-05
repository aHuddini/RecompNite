using System;
using System.IO;
using System.Text.RegularExpressions;
using RecompNite.Common;

namespace RecompNite.Install
{
    // decisions about where an install may live and what may be deleted; app ids and program names come from the remote catalog
    public static class InstallPaths
    {
        private static readonly Regex DeviceName = new Regex(@"^(con|prn|aux|nul|com[0-9]|lpt[0-9])(\..*)?$", RegexOptions.IgnoreCase);

        // the app id becomes a folder name, so only a plain single segment is accepted; the save backups' folder is reserved
        public static bool TryProjectFolder(string root, string appId, out string folder)
        {
            folder = null;
            if (string.IsNullOrWhiteSpace(appId) || appId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || appId.Trim('.').Length == 0 || appId.EndsWith(".") || appId.EndsWith(" ") || DeviceName.IsMatch(appId)
                || string.Equals(appId, Constants.SavesFolder, StringComparison.OrdinalIgnoreCase))
                return false;

            var candidate = Full(Path.Combine(root ?? "", appId));
            if (candidate == null || RelativeInside(root, candidate) != appId) return false;
            folder = candidate;
            return true;
        }

        internal static bool IsDeviceName(string name) => DeviceName.IsMatch(name ?? "");

        // never the root itself, never a sibling that merely shares its name as a prefix
        public static bool CanDeleteFolder(string root, string folder) => RelativeInside(root, folder) != null;

        // the path relative to folder when it lies strictly inside it, else null
        public static string RelativeInside(string folder, string path)
        {
            var parent = Full(folder);
            var full = Full(path);
            if (parent == null || full == null) return null;
            parent = parent.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            full = full.TrimEnd(Path.DirectorySeparatorChar);
            if (full.Length <= parent.Length || !full.StartsWith(parent, StringComparison.OrdinalIgnoreCase)) return null;
            return full.Substring(parent.Length);
        }

        // the normalised absolute path, or null when it is not a rooted path
        internal static string Full(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) return null;
            try { return Path.GetFullPath(path); }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return null;
            }
        }
    }
}

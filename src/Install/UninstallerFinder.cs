using System.IO;
using System.Linq;

namespace RecompNite.Install
{
    public static class UninstallerFinder
    {
        // Inno Setup's unins000.exe first, then any other uninstall*.exe; top level only
        public static string Find(string folder)
        {
            if (!Directory.Exists(folder)) return null;
            return new[] { "unins*.exe", "uninstall*.exe" }
                .Select(p => Directory.GetFiles(folder, p, SearchOption.TopDirectoryOnly).OrderBy(f => f).FirstOrDefault())
                .FirstOrDefault(f => f != null);
        }
    }
}

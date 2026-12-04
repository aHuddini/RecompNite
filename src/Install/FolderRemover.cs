using System.IO;

namespace RecompNite.Install
{
    public static class FolderRemover
    {
        // Deletes a folder that may hold read-only files (which make Directory.Delete fail on .NET Framework).
        // Links inside it are removed as links: nothing behind a junction or symlink is touched.
        public static void Delete(string folder)
        {
            var dir = new DirectoryInfo(folder);
            if (dir.Exists) Remove(dir);
        }

        private static void Remove(DirectoryInfo dir)
        {
            if (!IsLink(dir.Attributes))
            {
                foreach (var file in dir.GetFiles())
                {
                    if (!IsLink(file.Attributes) && file.IsReadOnly) file.IsReadOnly = false;
                    file.Delete();
                }
                foreach (var sub in dir.GetDirectories()) Remove(sub);
                if ((dir.Attributes & FileAttributes.ReadOnly) != 0) dir.Attributes &= ~FileAttributes.ReadOnly;
            }
            dir.Delete(false);
        }

        private static bool IsLink(FileAttributes a) => (a & FileAttributes.ReparsePoint) != 0;
    }
}

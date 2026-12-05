using System.IO;

namespace RecompNite.Common
{
    public static class AtomicFile
    {
        // temp file then swap, so a crash never leaves a half-written file at the real path
        public static void WriteAllText(string path, string text)
        {
            var temp = path + ".tmp";
            File.WriteAllText(temp, text);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        public static void WriteAllBytes(string path, byte[] bytes)
        {
            var temp = path + ".tmp";
            File.WriteAllBytes(temp, bytes);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }
}

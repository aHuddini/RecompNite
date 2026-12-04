using System;
using System.IO;
using System.Security.Cryptography;

namespace RecompNite.Install
{
    public static class ChecksumVerifier
    {
        // streams the file, so a multi-GB port is never held in memory; no expected hash is never a match
        public static bool Verify(string file, string sha256Hex)
        {
            if (string.IsNullOrWhiteSpace(sha256Hex)) return false;
            using (var stream = File.OpenRead(file))
            using (var sha = SHA256.Create())
            {
                var actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                return string.Equals(actual, sha256Hex.Trim(), StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}

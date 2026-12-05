using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace RecompNite.Launch
{
    public static class CommandLine
    {
        // one command line a program reads back as exactly these arguments (CommandLineToArgvW rules)
        public static string Join(IEnumerable<string> args) => string.Join(" ", args.Select(Quote));

        private static string Quote(string arg)
        {
            arg = arg ?? "";
            if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0) return arg;

            var sb = new StringBuilder("\"");
            var backslashes = 0;
            foreach (var c in arg)
            {
                if (c == '\\') backslashes++;
                else if (c == '"')
                {
                    // backslashes before a quote are doubled, and the quote itself escaped
                    sb.Append('\\', backslashes * 2 + 1).Append('"');
                    backslashes = 0;
                }
                else
                {
                    sb.Append('\\', backslashes).Append(c);
                    backslashes = 0;
                }
            }
            // backslashes before the closing quote must not escape it
            return sb.Append('\\', backslashes * 2).Append('"').ToString();
        }
    }
}

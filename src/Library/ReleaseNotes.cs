using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

namespace RecompNite.Library
{
    // A release's notes as a few lines of plain text: Markdown and HTML taken out, never rendered. The notes are the
    // port author's text from GitHub, so nothing in them becomes a link or a picture.
    public static class ReleaseNotes
    {
        // Tuning: the panel shows a release in a glance, its first lines; the cap keeps one long line from filling it
        public const int MaxLines = 3;
        public const int MaxChars = 220;

        private const RegexOptions Options = RegexOptions.CultureInvariant;
        private static readonly Regex Comment = new Regex(@"<!--.*?-->", Options | RegexOptions.Singleline);
        private static readonly Regex Fence = new Regex(@"^\s*(```|~~~)", Options);
        private static readonly Regex Heading = new Regex(@"^\s{0,3}#{1,6}(\s|$)", Options);
        private static readonly Regex Rule = new Regex(@"^\s*([-*_=]\s*){3,}$", Options);
        private static readonly Regex LinkDefinition = new Regex(@"^\s*\[[^\]]+\]:\s*\S+", Options);
        private static readonly Regex Image = new Regex(@"!\[[^\]]*\]\([^)]*\)", Options);
        private static readonly Regex Link = new Regex(@"\[([^\]]*)\]\([^)]*\)", Options);
        private static readonly Regex ReferenceLink = new Regex(@"\[([^\]]+)\]\[[^\]]*\]", Options);
        // an address, and GitHub's " in <pull request>" before it
        private static readonly Regex Url = new Regex(@"(\s+in)?\s*<?https?://\S+", Options | RegexOptions.IgnoreCase);
        private static readonly Regex Tag = new Regex(@"<[^>]*>", Options);
        private static readonly Regex Quote = new Regex(@"^\s*(>\s?)+", Options);
        private static readonly Regex Bullet = new Regex(@"^\s*[-*+]\s+", Options);
        private static readonly Regex Marks = new Regex(@"\*\*|__|~~|`", Options);
        private static readonly Regex Emphasis = new Regex(@"(?<![\w*])\*(?=\S)(.+?)(?<=\S)\*(?![\w*])|(?<![\w_])_(?=\S)(.+?)(?<=\S)_(?![\w_])", Options);
        private static readonly Regex Spaces = new Regex(@"\s{2,}", Options);
        private static readonly Regex Wordy = new Regex(@"[\p{L}\p{N}]", Options);

        // the first lines with words in them, joined by line breaks; null when there are none
        public static string Excerpt(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return null;
            var lines = new List<string>();
            var inCode = false;
            foreach (var raw in Comment.Replace(body, "").Split('\n'))
            {
                if (Fence.IsMatch(raw)) { inCode = !inCode; continue; }
                if (inCode || Heading.IsMatch(raw) || Rule.IsMatch(raw) || LinkDefinition.IsMatch(raw)) continue;
                var line = ReferenceLink.Replace(Link.Replace(Image.Replace(raw, ""), "$1"), "$1");
                var hadUrl = Url.IsMatch(line);
                line = Tag.Replace(Url.Replace(line, ""), "");
                line = Bullet.Replace(Quote.Replace(line, ""), "• ");
                line = Emphasis.Replace(Marks.Replace(line, ""), m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
                line = Spaces.Replace(WebUtility.HtmlDecode(line), " ").Trim();
                // a label whose address was taken out ("Full Changelog:") says nothing now
                if (!Wordy.IsMatch(line) || hadUrl && line.EndsWith(":")) continue;
                lines.Add(line);
                if (lines.Count == MaxLines) break;
            }
            if (lines.Count == 0) return null;
            var text = string.Join("\n", lines);
            return text.Length <= MaxChars ? text : text.Substring(0, MaxChars - 1).TrimEnd() + "…";
        }
    }
}

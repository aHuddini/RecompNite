using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace RecompNite.Library
{
    // A release's notes as a few lines of plain text: Markdown and HTML taken out, never rendered. The notes are the
    // port author's text from GitHub, so nothing in them becomes a link or a picture, and no body, however written,
    // can keep the reader busy: it is cut short first, comments go without a regex, and every pattern has a timeout.
    public static class ReleaseNotes
    {
        // Tuning: the panel shows a release in a glance, its first lines; the cap keeps one long line from filling it
        public const int MaxLines = 3;
        public const int MaxChars = 220;
        // Tuning: three lines of 220 characters are near the start of any body; GitHub allows ~125 KB, so the rest is
        // cut before any pattern sees it
        private const int MaxBodyChars = 16 * 1024;
        private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);

        private const RegexOptions Options = RegexOptions.CultureInvariant;
        private static readonly Regex Fence = Pattern(@"^\s*(```|~~~)");
        private static readonly Regex Heading = Pattern(@"^\s{0,3}#{1,6}(\s|$)");
        private static readonly Regex Rule = Pattern(@"^\s*([-*_=]\s*){3,}$");
        private static readonly Regex LinkDefinition = Pattern(@"^\s*\[[^\]]+\]:\s*\S+");
        private static readonly Regex Image = Pattern(@"!\[[^\]]*\]\([^)]*\)");
        private static readonly Regex Link = Pattern(@"\[([^\]]*)\]\([^)]*\)");
        private static readonly Regex ReferenceLink = Pattern(@"\[([^\]]+)\]\[[^\]]*\]");
        // an address, and GitHub's " in <pull request>" before it
        private static readonly Regex Url = Pattern(@"(\s+in)?\s*<?https?://\S+", RegexOptions.IgnoreCase);
        private static readonly Regex Quote = Pattern(@"^\s*(>\s?)+");
        private static readonly Regex Bullet = Pattern(@"^\s*[-*+]\s+");
        private static readonly Regex Marks = Pattern(@"\*\*|__|~~|`");
        // *a* and _a_; never past the next marker, so an unclosed one is not searched to the end of the line
        private static readonly Regex Emphasis = Pattern(@"(?<![\w*])\*(?=\S)([^*]+?)(?<=\S)\*(?![\w*])|(?<![\w_])_(?=\S)([^_]+?)(?<=\S)_(?![\w_])");
        private static readonly Regex Spaces = Pattern(@"\s{2,}");
        private static readonly Regex Wordy = Pattern(@"[\p{L}\p{N}]");

        private static Regex Pattern(string pattern, RegexOptions extra = RegexOptions.None) => new Regex(pattern, Options | extra, MatchTimeout);

        // the first lines with words in them, joined by line breaks; null when there are none, or the body takes too
        // long to read
        public static string Excerpt(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return null;
            if (body.Length > MaxBodyChars) body = body.Substring(0, MaxBodyChars);
            try { return Lines(WithoutTags(WithoutComments(body))); }
            catch (RegexMatchTimeoutException) { return null; }
        }

        private static string Lines(string body)
        {
            var lines = new List<string>();
            var inCode = false;
            foreach (var raw in body.Split('\n'))
            {
                if (Fence.IsMatch(raw)) { inCode = !inCode; continue; }
                if (inCode || Heading.IsMatch(raw) || Rule.IsMatch(raw) || LinkDefinition.IsMatch(raw)) continue;
                var line = ReferenceLink.Replace(Link.Replace(Image.Replace(raw, ""), "$1"), "$1");
                var hadUrl = Url.IsMatch(line);
                line = Url.Replace(line, "");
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

        // <tag ...> taken out by scanning, before the text is cut into lines: a tag may span lines, and its address
        // must not be cut out first, taking the closing > with it. Only "<" before a letter or "/" opens one, so
        // "a < b" stays; "<https://..>" is an address, left for the line's own handling. An unclosed one is left as text.
        private static string WithoutTags(string text)
        {
            var kept = new StringBuilder(text.Length);
            var at = 0;
            while (true)
            {
                var open = text.IndexOf('<', at);
                if (open < 0 || open + 1 >= text.Length) return kept.Append(text, at, text.Length - at).ToString();
                var next = text[open + 1];
                var opens = (char.IsLetter(next) || next == '/') && string.Compare(text, open + 1, "http", 0, 4, StringComparison.OrdinalIgnoreCase) != 0;
                var close = opens ? text.IndexOf('>', open + 1) : -1;
                // no > left at all: nothing after this can close either, so one scan, never one per "<"
                if (opens && close < 0) return kept.Append(text, at, text.Length - at).ToString();
                if (!opens)
                {
                    kept.Append(text, at, open + 1 - at);
                    at = open + 1;
                    continue;
                }
                kept.Append(text, at, open - at);
                at = close + 1;
            }
        }

        // <!-- ... --> taken out by scanning, one pass; an unclosed one takes the rest of the text with it
        private static string WithoutComments(string text)
        {
            var kept = new StringBuilder(text.Length);
            var at = 0;
            while (true)
            {
                var open = text.IndexOf("<!--", at, StringComparison.Ordinal);
                if (open < 0) return kept.Append(text, at, text.Length - at).ToString();
                kept.Append(text, at, open - at);
                var close = text.IndexOf("-->", open + 4, StringComparison.Ordinal);
                if (close < 0) return kept.ToString();
                at = close + 3;
            }
        }
    }
}

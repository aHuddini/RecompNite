using System;
using System.IO;
using System.Text.RegularExpressions;

namespace RecompNite.Launch
{
    public class PlaceholderContext
    {
        public string Install { get; set; }
        public string Data { get; set; }
        public string Game { get; set; }
        public string Documents { get; set; }
        public string Local { get; set; }
        public string Config { get; set; }
        public string AppData { get; set; }
        public string Home { get; set; }

        public static PlaceholderContext For(string install, string game)
        {
            string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
            return new PlaceholderContext
            {
                Install = install,
                Data = install + "\\recompdata",
                Game = game,
                Documents = Folder(Environment.SpecialFolder.MyDocuments),
                Local = Folder(Environment.SpecialFolder.LocalApplicationData),
                Config = Folder(Environment.SpecialFolder.ApplicationData),
                AppData = Folder(Environment.SpecialFolder.ApplicationData),
                Home = Folder(Environment.SpecialFolder.UserProfile)
            };
        }
    }

    public static class Placeholders
    {
        private static readonly Regex Token = new Regex(@"\{(install|data|game|input:game|documents|local|config|appdata|home)\}");

        // unknown placeholders stay as written; every value in a manifest is a Windows path or a plain word, so "/" becomes "\"
        public static string Resolve(string template, PlaceholderContext c)
        {
            var resolved = Token.Replace(template ?? "", m => Value(m.Groups[1].Value, c) ?? "");
            return resolved.Replace('/', '\\');
        }

        // true when the template asks for the player's game file
        public static bool UsesGame(string template) =>
            template != null && (template.Contains("{game}") || template.Contains("{input:game}"));

        private static string Value(string name, PlaceholderContext c)
        {
            switch (name)
            {
                case "install": return c.Install;
                case "data": return c.Data;
                case "game":
                case "input:game": return c.Game;
                case "documents": return c.Documents;
                case "local": return c.Local;
                case "config": return c.Config;
                case "appdata": return c.AppData;
                default: return c.Home;
            }
        }
    }
}

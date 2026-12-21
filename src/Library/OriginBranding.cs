using System;
using System.Collections.Generic;
using System.Linq;

namespace RecompNite.Library
{
    // The console a recomp came from, as Playnite names it: the source "Recomp <name>", its platform and its banner file
    public class OriginPlatform
    {
        public string SpecId { get; set; }
        public string Name { get; set; }
        public string SourceName => OriginBranding.SourcePrefix + Name;
    }

    public static class OriginBranding
    {
        public const string SourcePrefix = "Recomp ";
        public const string PcPlatformName = "PC (Recomp)";
        public const string Tag = "Recomp";

        // Playnite's built-in platform names, by specification id
        private static readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["xbox"] = "Microsoft Xbox", ["xbox360"] = "Microsoft Xbox 360", ["xbox_one"] = "Microsoft Xbox One",
            ["xbox_series"] = "Microsoft Xbox Series", ["nintendo_64"] = "Nintendo 64", ["sony_playstation"] = "Sony PlayStation",
            ["sony_playstation2"] = "Sony PlayStation 2", ["sony_playstation3"] = "Sony PlayStation 3",
            ["sony_playstation4"] = "Sony PlayStation 4", ["sony_playstation5"] = "Sony PlayStation 5",
            ["nintendo_gamecube"] = "Nintendo GameCube", ["nintendo_wii"] = "Nintendo Wii", ["nintendo_wiiu"] = "Nintendo Wii U",
            ["nintendo_super_nes"] = "Super Nintendo Entertainment System", ["nintendo_nes"] = "Nintendo Entertainment System",
            ["nintendo_gameboy"] = "Nintendo Game Boy", ["nintendo_gameboycolor"] = "Nintendo Game Boy Color",
            ["nintendo_gameboyadvance"] = "Nintendo Game Boy Advance", ["nintendo_ds"] = "Nintendo DS", ["nintendo_3ds"] = "Nintendo 3DS",
            ["nintendo_switch"] = "Nintendo Switch", ["nintendo_switch2"] = "Nintendo Switch 2",
            ["nintendo_virtualboy"] = "Nintendo Virtual Boy", ["sega_dreamcast"] = "Sega Dreamcast", ["sega_saturn"] = "Sega Saturn",
            ["sega_genesis"] = "Sega Genesis", ["sega_32x"] = "Sega 32X", ["sega_gamegear"] = "Sega Game Gear", ["sony_psp"] = "Sony PSP",
            ["sony_vita"] = "Sony PlayStation Vita", ["nec_turbografx_16"] = "NEC TurboGrafx 16", ["philips_cdi"] = "Philips CD-i",
            ["commodore_amiga"] = "Commodore Amiga", ["pc_windows"] = "PC (Windows)"
        };

        // null when the game names no origin; an unknown origin keeps its short name and has no specification id
        public static OriginPlatform Resolve(string origin)
        {
            if (string.IsNullOrWhiteSpace(origin)) return null;
            var spec = PlatformMap.ToSpecId(origin);
            if (spec != null && Names.TryGetValue(spec, out var name)) return new OriginPlatform { SpecId = spec, Name = name };
            return new OriginPlatform { SpecId = null, Name = PlatformMap.ShortName(origin) };
        }

        public class FieldPlan
        {
            public Guid SourceId { get; set; }
            public List<Guid> PlatformIds { get; set; }
            public List<Guid> TagIds { get; set; }
            public bool Changed { get; set; }
        }

        // Source set, platforms exactly [origin, PC (Recomp)], the tag added to the others; Changed false when it is all there
        public static FieldPlan Plan(Guid currentSource, IList<Guid> currentPlatforms, IList<Guid> currentTags, Guid source, Guid origin, Guid pc, Guid tag)
        {
            var platforms = new List<Guid> { origin, pc };
            var tags = currentTags?.ToList() ?? new List<Guid>();
            var tagMissing = !tags.Contains(tag);
            if (tagMissing) tags.Add(tag);
            var platformsSame = currentPlatforms != null && currentPlatforms.SequenceEqual(platforms);
            return new FieldPlan
            {
                SourceId = source, PlatformIds = platforms, TagIds = tags,
                Changed = currentSource != source || !platformsSame || tagMissing
            };
        }

        // a file name Windows accepts: what it does not is dropped
        public static string FileName(string sourceName)
        {
            var bad = System.IO.Path.GetInvalidFileNameChars();
            return new string(sourceName.Where(c => !bad.Contains(c)).ToArray()).Trim() + ".png";
        }
    }
}

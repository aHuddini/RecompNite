using System.Collections.Generic;

namespace RecompNite.Library
{
    // RecompLauncher origin id to the Playnite platform specification id, and to a short name
    public static class PlatformMap
    {
        private static readonly Dictionary<string, string> Map = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            ["xbox"] = "xbox", ["x360"] = "xbox360", ["xone"] = "xbox_one", ["xseries"] = "xbox_series",
            ["n64"] = "nintendo_64", ["ps1"] = "sony_playstation", ["ps2"] = "sony_playstation2",
            ["ps3"] = "sony_playstation3", ["ps4"] = "sony_playstation4", ["ps5"] = "sony_playstation5",
            ["gc"] = "nintendo_gamecube", ["wii"] = "nintendo_wii", ["wiiu"] = "nintendo_wiiu",
            ["snes"] = "nintendo_super_nes", ["nes"] = "nintendo_nes", ["gb"] = "nintendo_gameboy",
            ["gbc"] = "nintendo_gameboycolor", ["gba"] = "nintendo_gameboyadvance", ["ds"] = "nintendo_ds",
            ["3ds"] = "nintendo_3ds", ["switch"] = "nintendo_switch", ["switch2"] = "nintendo_switch2",
            ["vb"] = "nintendo_virtualboy", ["dc"] = "sega_dreamcast", ["saturn"] = "sega_saturn",
            ["genesis"] = "sega_genesis", ["s32x"] = "sega_32x", ["gg"] = "sega_gamegear", ["psp"] = "sony_psp",
            ["vita"] = "sony_vita", ["pce"] = "nec_turbografx_16", ["cdi"] = "philips_cdi",
            ["amiga"] = "commodore_amiga", ["pc"] = "pc_windows"
        };

        // the short name a tile's pill and the platform filter show
        private static readonly Dictionary<string, string> Short = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            ["xbox"] = "Xbox", ["x360"] = "Xbox 360", ["xone"] = "Xbox One", ["xseries"] = "Xbox Series",
            ["n64"] = "N64", ["ps1"] = "PS1", ["ps2"] = "PS2", ["ps3"] = "PS3", ["ps4"] = "PS4", ["ps5"] = "PS5",
            ["gc"] = "GameCube", ["wii"] = "Wii", ["wiiu"] = "Wii U", ["snes"] = "SNES", ["nes"] = "NES", ["gb"] = "Game Boy",
            ["gbc"] = "GBC", ["gba"] = "GBA", ["ds"] = "NDS", ["3ds"] = "3DS", ["switch"] = "Switch", ["switch2"] = "Switch 2",
            ["vb"] = "Virtual Boy", ["dc"] = "Dreamcast", ["saturn"] = "Saturn", ["genesis"] = "Genesis", ["s32x"] = "32X",
            ["gg"] = "Game Gear", ["psp"] = "PSP", ["vita"] = "Vita", ["pce"] = "TG-16", ["cdi"] = "CD-i",
            ["amiga"] = "Amiga", ["pc"] = "PC", ["arcade"] = "Arcade", ["mobile"] = "Mobile", ["other"] = "Other"
        };

        public static string ToSpecId(string origin)
        {
            return origin != null && Map.TryGetValue(origin, out var id) ? id : null;
        }

        // an origin RecompNite does not know yet shows its id in capitals; null for none
        public static string ShortName(string origin)
        {
            if (string.IsNullOrWhiteSpace(origin)) return null;
            return Short.TryGetValue(origin, out var name) ? name : origin.Trim().ToUpperInvariant();
        }
    }
}

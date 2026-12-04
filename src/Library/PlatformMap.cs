using System.Collections.Generic;

namespace RecompNite.Library
{
    // RecompLauncher origin id to the Playnite platform specification id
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

        public static string ToSpecId(string origin)
        {
            return origin != null && Map.TryGetValue(origin, out var id) ? id : null;
        }
    }
}

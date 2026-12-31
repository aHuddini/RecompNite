using System;
using System.Diagnostics;
using System.IO;
using Playnite.SDK;
using Playnite.SDK.Plugins;
using RecompNite.Common;
using RecompNite.Launch;

namespace RecompNite.Playnite
{
    // Opens RecompLauncher itself, in its Big Picture mode from Playnite's fullscreen mode
    public class RecompLauncherClient : LibraryClient
    {
        private readonly IPlayniteAPI _api;

        public RecompLauncherClient(IPlayniteAPI api) => _api = api;

        public override bool IsInstalled => ViaLauncher.Find() != null;

        // Playnite shows what this throws, from either menu
        public override void Open()
        {
            var program = ViaLauncher.Find() ?? throw new FileNotFoundException("RecompLauncher was not found.");
            Process.Start(ViaLauncher.OpenInfo(program, _api.ApplicationInfo.Mode == ApplicationMode.Fullscreen))?.Dispose();
        }
    }

    // Playnite names an entry in its third-party clients menu after the library it belongs to and allows one per library,
    // so RecompLauncher has a library of its own there. It never holds a game: those stay in RecompNite's.
    public class RecompLauncherLibrary : LibraryPlugin
    {
        public override Guid Id { get; } = Guid.Parse("3eeeb651-374f-4ea7-aa00-1f915559d12f");

        public override string Name => Constants.FullListSourceName;

        public override LibraryClient Client { get; }

        public RecompLauncherLibrary(IPlayniteAPI api) : base(api)
        {
            Properties = new LibraryPluginProperties();
            Client = new RecompLauncherClient(api);
        }
    }
}

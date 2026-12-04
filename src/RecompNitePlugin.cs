using System;
using System.Collections.Generic;
using Playnite.SDK;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;
using RecompNite.Common;

namespace RecompNite
{
    public class RecompNitePlugin : LibraryPlugin
    {
        public override Guid Id { get; } = Guid.Parse("6fd4556b-d593-4b98-b932-c8c149fcb888");

        public override string Name => "RecompNite";

        public RecompNitePlugin(IPlayniteAPI api) : base(api)
        {
        }

        public override IEnumerable<GameMetadata> GetGames(LibraryGetGamesArgs args)
        {
            return new List<GameMetadata>();
        }
    }
}

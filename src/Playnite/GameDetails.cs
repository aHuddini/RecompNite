using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Playnite.SDK;
using Playnite.SDK.Models;
using RecompNite.Catalog;
using RecompNite.Library;
using RecompNite.Net;
using RecompNite.UI;

namespace RecompNite.Playnite
{
    // Gives a library game the pictures and details RecompNite would import it with, once the player agrees to lose the
    // ones it has. Everything is downloaded first: a picture that cannot be had leaves the old one in place.
    public class GameDetails
    {
        private static readonly ILogger _logger = LogManager.GetLogger();

        private readonly IGameDatabaseAPI _db;
        private readonly IDialogsFactory _dialogs;
        private readonly ImageFetcher _images;
        private readonly string _workDir;

        public GameDetails(IGameDatabaseAPI db, IDialogsFactory dialogs, ImageFetcher images, string dataPath)
        {
            _db = db;
            _dialogs = dialogs;
            _images = images;
            _workDir = Path.Combine(dataPath, "artwork");
        }

        // On the UI thread. True when the game has a new icon, which then needs its badge.
        public bool Replace(Game game, LibraryEntry entry, RlApp app)
        {
            var replace = new MessageBoxOption("Replace");
            if (_dialogs.ShowMessage("Replace the artwork and details of " + game.Name + " with RecompNite's?", game.Name, MessageBoxImage.Question,
                    new List<MessageBoxOption> { replace, new MessageBoxOption("Keep mine", true, true) }) != replace) return false;

            var details = GameMetadataMapper.Map(entry, app, null);
            byte[] icon = null, cover = null, background = null;
            var result = _dialogs.ActivateGlobalProgress(async a =>
            {
                var all = await Task.WhenAll(new[] { details.Icon ?? details.CoverImage, details.CoverImage, details.BackgroundImage }
                    .Select(f => Picture(f?.Path, a.CancelToken))).ConfigureAwait(false);
                icon = all[0];
                cover = all[1];
                background = all[2];
            }, new GlobalProgressOptions("Downloading artwork…", true));
            if (result.Canceled) return false;
            if (result.Error != null) throw result.Error;

            // read again: a sync may have changed the game while the pictures were coming
            var current = _db.Games.Get(game.Id);
            if (current == null) return false;
            if (details.Platforms != null) current.PlatformIds = _db.Platforms.Add(details.Platforms).Select(p => p.Id).ToList();
            current.TagIds = With(current.TagIds, _db.Tags.Add(details.Tags));
            current.FeatureIds = With(current.FeatureIds, _db.Features.Add(details.Features));
            GameMetadataMapper.CopyText(details, current);

            var old = new List<string>();
            string Swap(string now, byte[] picture, string link)
            {
                var file = picture == null ? null : Store(current.Id, picture, link);
                if (file == null) return now;
                old.Add(now);
                return file;
            }
            var iconBefore = current.Icon;
            current.Icon = Swap(current.Icon, icon, (details.Icon ?? details.CoverImage)?.Path);
            current.CoverImage = Swap(current.CoverImage, cover, details.CoverImage?.Path);
            current.BackgroundImage = Swap(current.BackgroundImage, background, details.BackgroundImage?.Path);
            _db.Games.Update(current);
            // only once the game no longer points at them
            foreach (var file in old.Where(IconBadgePlan.IsDatabaseFile)) _db.RemoveFile(file);

            if ((details.CoverImage != null && cover == null) || (details.BackgroundImage != null && background == null))
                _dialogs.ShowErrorMessage("Some artwork could not be downloaded, so the old pictures stay.", current.Name);
            return current.Icon != iconBefore;
        }

        private static List<Guid> With<T>(IEnumerable<Guid> ids, IEnumerable<T> added) where T : DatabaseObject =>
            (ids ?? new Guid[0]).Union(added.Select(a => a.Id)).ToList();

        // null when it cannot be had or is no picture
        private async Task<byte[]> Picture(string url, CancellationToken ct)
        {
            if (url == null) return null;
            try
            {
                var bytes = await _images.FetchAsync(url, ct, false).ConfigureAwait(false);
                return SafeImage.Read(bytes, 1, 1) == null ? null : bytes;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.Warn(ex, "Could not download " + url + ".");
                return null;
            }
        }

        // Playnite keeps a copy under the game; it takes a file, not bytes
        private string Store(Guid id, byte[] picture, string link)
        {
            Directory.CreateDirectory(_workDir);
            var png = new Uri(link).AbsolutePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
            var temp = Path.Combine(_workDir, Guid.NewGuid().ToString("N") + (png ? ".png" : ".jpg"));
            try
            {
                File.WriteAllBytes(temp, picture);
                return _db.AddFile(temp, id);
            }
            finally { File.Delete(temp); }
        }
    }
}

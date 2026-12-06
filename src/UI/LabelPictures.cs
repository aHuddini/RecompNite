using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Playnite.SDK;
using RecompNite.Catalog;

namespace RecompNite.UI
{
    // a platform's case-top strip; Image is null until it has loaded, and the cover shows without it meanwhile
    public class LabelPicture : ObservableObject
    {
        private ImageSource _image;

        public ImageSource Image
        {
            get => _image;
            set
            {
                _image = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(Shown));
            }
        }

        public bool Shown => _image != null;
    }

    // The platform strips, decoded once a session at the size a tile's cover draws them and shared by every cover that
    // shows them; the catalog has about twenty
    public static class LabelPictures
    {
        private static readonly Dictionary<string, LabelPicture> Pictures = new Dictionary<string, LabelPicture>();

        // fetches and decodes a strip; set by the Recomps view. Read on the UI thread only.
        internal static Func<PlatformLabel, Task<ImageSource>> Fetch { get; set; }

        public static LabelPicture For(PlatformLabel label)
        {
            if (label == null) return null;
            if (Pictures.TryGetValue(label.Url, out var picture)) return picture;
            picture = new LabelPicture();
            Pictures[label.Url] = picture;
            Load(picture, label);
            return picture;
        }

        // offline or refused: the covers show without it, and the tiles keep the platform's text pill
        private static async void Load(LabelPicture picture, PlatformLabel label)
        {
            if (label.File != null)
            {
                picture.Image = FromFile(label.File);
                return;
            }
            if (Fetch == null) return;
            try { picture.Image = await Fetch(label); }
            catch (Exception) { }
        }

        // one of RecompNite's own strips: read whole into memory, so the file is not held open; null when unreadable
        private static ImageSource FromFile(string path)
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(path);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch (Exception) { return null; }
        }
    }

    public class LabelPictureConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => LabelPictures.For(value as PlatformLabel);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}

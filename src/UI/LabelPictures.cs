using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Media;
using Playnite.SDK;
using RecompNite.Catalog;

namespace RecompNite.UI
{
    // a platform's strip as a pill shows it; Image is null until it has loaded, and the text pill shows meanwhile
    public class LabelPicture : ObservableObject
    {
        private ImageSource _image;

        public double Width { get; }

        public ImageSource Image
        {
            get => _image;
            set { _image = value; OnPropertyChanged(); }
        }

        public LabelPicture(double width) => Width = width;
    }

    // The platform strips, decoded once a session at a pill's height and shared by every tile that shows them; the
    // catalog has about twenty
    public static class LabelPictures
    {
        // Tuning: a text pill's height
        public const double Height = 16;

        private static readonly Dictionary<string, LabelPicture> Pictures = new Dictionary<string, LabelPicture>();

        // fetches and decodes a strip, url to picture; set by the Recomps view. Read on the UI thread only.
        internal static Func<string, Task<ImageSource>> Fetch { get; set; }

        public static LabelPicture For(PlatformLabel label)
        {
            if (label == null) return null;
            if (Pictures.TryGetValue(label.Url, out var picture)) return picture;
            picture = new LabelPicture(Math.Round(Height * label.Aspect));
            Pictures[label.Url] = picture;
            Load(picture, label.Url);
            return picture;
        }

        // offline or refused: the text pill stays
        private static async void Load(LabelPicture picture, string url)
        {
            if (Fetch == null) return;
            try { picture.Image = await Fetch(url); }
            catch (Exception) { }
        }
    }

    public class LabelPictureConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => LabelPictures.For(value as PlatformLabel);

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}

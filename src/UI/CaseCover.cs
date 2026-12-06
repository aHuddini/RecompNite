using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RecompNite.Catalog;
using RecompNite.Library;

namespace RecompNite.UI
{
    // A game's cover with its platform's case-top strip where the case has one: across the top, over the art or, when
    // the label pushes it, above it. Until the strip has loaded, or where the platform has none, the art fills the cover.
    public class CaseCover : Grid
    {
        // Tuning: how far an uninstalled game's cover goes toward grey; enough to tell at a glance, not so far the art is lost
        private const double MutedAmount = 0.45;
        // one shared, frozen effect for every muted cover
        private static readonly DesaturateEffect Muting = MakeMuting();

        public static readonly DependencyProperty MutedProperty = DependencyProperty.Register(
            nameof(Muted), typeof(bool), typeof(CaseCover), new PropertyMetadata(false, (d, e) => ((CaseCover)d).Effect = (bool)e.NewValue ? Muting : null));

        public static readonly DependencyProperty CoverProperty = DependencyProperty.Register(
            nameof(Cover), typeof(ImageSource), typeof(CaseCover), new PropertyMetadata(null, (d, e) => ((CaseCover)d)._art.Source = (ImageSource)e.NewValue));

        public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
            nameof(Label), typeof(PlatformLabel), typeof(CaseCover), new PropertyMetadata(null, (d, e) => ((CaseCover)d).LabelChanged()));

        private readonly Image _art = new Image { Stretch = Stretch.UniformToFill };
        private readonly Image _strip = new Image { Stretch = Stretch.Fill, VerticalAlignment = VerticalAlignment.Top };
        private LabelPicture _picture;

        public ImageSource Cover
        {
            get => (ImageSource)GetValue(CoverProperty);
            set => SetValue(CoverProperty, value);
        }

        public PlatformLabel Label
        {
            get => (PlatformLabel)GetValue(LabelProperty);
            set => SetValue(LabelProperty, value);
        }

        // true: the cover and its strip drawn part grey, for a game not installed
        public bool Muted
        {
            get => (bool)GetValue(MutedProperty);
            set => SetValue(MutedProperty, value);
        }

        private static DesaturateEffect MakeMuting()
        {
            var effect = new DesaturateEffect { Amount = MutedAmount };
            effect.Freeze();
            return effect;
        }

        public CaseCover()
        {
            ClipToBounds = true;
            RenderOptions.SetBitmapScalingMode(_art, BitmapScalingMode.HighQuality);
            RenderOptions.SetBitmapScalingMode(_strip, BitmapScalingMode.HighQuality);
            Children.Add(_art);
            Children.Add(_strip);
            SizeChanged += (s, e) => Place();
        }

        private void LabelChanged()
        {
            // weak: the pictures live all session, covers come and go as the shelves scroll
            if (_picture != null) PropertyChangedEventManager.RemoveHandler(_picture, PictureChanged, nameof(LabelPicture.Image));
            _picture = LabelPictures.For(Label);
            if (_picture != null) PropertyChangedEventManager.AddHandler(_picture, PictureChanged, nameof(LabelPicture.Image));
            Place();
        }

        private void PictureChanged(object sender, PropertyChangedEventArgs e) => Place();

        private void Place()
        {
            var label = Label;
            var image = _picture?.Image;
            if (label == null || image == null || ActualWidth <= 0)
            {
                _strip.Source = null;
                _strip.Visibility = Visibility.Collapsed;
                _art.Margin = new Thickness(0);
                return;
            }
            var (top, height, artTop) = Browse.CaseStrip(ActualWidth, ActualHeight, label.Aspect, label.Top, label.Push);
            _strip.Source = image;
            _strip.Visibility = Visibility.Visible;
            _strip.Margin = new Thickness(0, top, 0, 0);
            _strip.Height = height;
            _art.Margin = new Thickness(0, artTop, 0, 0);
        }
    }
}

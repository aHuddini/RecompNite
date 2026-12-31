using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using RecompNite.Library;

namespace RecompNite.UI
{
    public partial class PillsControl : UserControl
    {
        public static readonly DependencyProperty PillsProperty = DependencyProperty.Register(
            nameof(Pills), typeof(IEnumerable<Pill>), typeof(PillsControl));

        public IEnumerable<Pill> Pills
        {
            get => (IEnumerable<Pill>)GetValue(PillsProperty);
            set => SetValue(PillsProperty, value);
        }

        public PillsControl()
        {
            InitializeComponent();
        }
    }

    // dark enough that the white text stays readable on every theme
    public class PillBrushConverter : IValueConverter
    {
        private static readonly Brush Neutral = Frozen(0x54, 0x6E, 0x7A);
        private static readonly Brush Good = Frozen(0x2E, 0x7D, 0x32);
        private static readonly Brush Info = Frozen(0x15, 0x65, 0xC0);
        private static readonly Brush Warn = Frozen(0x9A, 0x5B, 0x00);
        private static readonly Brush Bad = Frozen(0xC6, 0x28, 0x28);
        // takes the pill or its kind
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            switch ((value as Pill)?.Kind ?? value as PillKind?)
            {
                case PillKind.Good: return Good;
                case PillKind.Info: return Info;
                case PillKind.Warn: return Warn;
                case PillKind.Bad: return Bad;
                default: return Neutral;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}

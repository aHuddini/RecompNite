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
        // RecompHaven's grades, best to worst: gold, green, blue, amber, red
        private static readonly Dictionary<string, Brush> Grades = new Dictionary<string, Brush>
        {
            ["S"] = Gradient(0x8D, 0x6E, 0x00, 0xC9, 0x9A, 0x1E),
            ["A"] = Gradient(0x1B, 0x5E, 0x20, 0x3C, 0x93, 0x40),
            ["B"] = Gradient(0x0D, 0x47, 0xA1, 0x1E, 0x7B, 0xD6),
            ["C"] = Gradient(0x8A, 0x4B, 0x00, 0xB8, 0x6E, 0x00),
            ["D"] = Gradient(0x8E, 0x1B, 0x1B, 0xC6, 0x3A, 0x3A),
        };

        // takes the pill; a bare PillKind still works
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var pill = value as Pill;
            if (pill?.Grade != null && Grades.TryGetValue(pill.Grade, out var grade)) return grade;
            switch (pill?.Kind ?? value as PillKind?)
            {
                case PillKind.Good: return Good;
                case PillKind.Info: return Info;
                case PillKind.Warn: return Warn;
                case PillKind.Bad: return Bad;
                default: return Neutral;
            }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();

        private static Brush Gradient(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2)
        {
            var brush = new LinearGradientBrush(Color.FromRgb(r1, g1, b1), Color.FromRgb(r2, g2, b2), 0);
            brush.Freeze();
            return brush;
        }

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}

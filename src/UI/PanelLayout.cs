using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace RecompNite.UI
{
    // the width of one tile in a wrapping row: "wide narrow threshold" columns, e.g. "3 2 440" is three a row from
    // 440 px of content, two below. The row's items carry an 8 px right margin that the row's own -8 margin takes back.
    public class TileWidthConverter : IValueConverter
    {
        private const double Gap = 8;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var width = value is double w ? w : 0;
            var p = ((parameter as string) ?? "1 1 0").Split(' ');
            var columns = width - Gap >= double.Parse(p[2], CultureInfo.InvariantCulture) ? int.Parse(p[0]) : int.Parse(p[1]);
            // a pixel short of an exact fit, so layout rounding never pushes the last tile to a new row
            return width <= 0 ? double.NaN : Math.Max(1, Math.Floor(width / columns) - 1);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    // a graded score badge's background; a plain badge keeps the card colour its style gives
    public class GradeBrushConverter : IValueConverter
    {
        // RecompHaven's grades, best to worst: gold, green, blue, amber, red
        private static readonly Dictionary<string, Brush> Grades = new Dictionary<string, Brush>
        {
            ["S"] = Gradient(0x8D, 0x6E, 0x00, 0xC9, 0x9A, 0x1E),
            ["A"] = Gradient(0x1B, 0x5E, 0x20, 0x3C, 0x93, 0x40),
            ["B"] = Gradient(0x0D, 0x47, 0xA1, 0x1E, 0x7B, 0xD6),
            ["C"] = Gradient(0x8A, 0x4B, 0x00, 0xB8, 0x6E, 0x00),
            ["D"] = Gradient(0x8E, 0x1B, 0x1B, 0xC6, 0x3A, 0x3A),
        };

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value is string g && Grades.TryGetValue(g, out var brush) ? brush : DependencyProperty.UnsetValue;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();

        private static Brush Gradient(byte r1, byte g1, byte b1, byte r2, byte g2, byte b2)
        {
            var brush = new LinearGradientBrush(Color.FromRgb(r1, g1, b1), Color.FromRgb(r2, g2, b2), 45);
            brush.Freeze();
            return brush;
        }
    }
}

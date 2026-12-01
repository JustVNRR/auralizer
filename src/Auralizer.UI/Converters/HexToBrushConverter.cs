using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace Auralizer.UI.Converters;

public sealed class HexToBrushConverter : IValueConverter
{
    public static readonly HexToBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string hex && !string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex, out Color color))
        {
            return new SolidColorBrush(color);
        }

        return new SolidColorBrush(Colors.SlateGray);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

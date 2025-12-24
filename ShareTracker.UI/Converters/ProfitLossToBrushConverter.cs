using System;
using Avalonia.Data.Converters;
using System.Globalization;
using Avalonia.Media;

namespace ShareTracker.UI.Converters
{
    public class ProfitLossToBrushConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value == null) return Avalonia.Media.Brushes.Transparent;
            if (value is decimal d)
            {
                return d >= 0 ? Avalonia.Media.Brushes.Green : Avalonia.Media.Brushes.Red;
            }
            if (value is double db)
            {
                return db >= 0 ? Avalonia.Media.Brushes.Green : Avalonia.Media.Brushes.Red;
            }
            return Avalonia.Media.Brushes.Transparent;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}

using System.Globalization;
using System.Windows.Data;

namespace Rcmd;

/// <summary>Shown while the trigger is held: every app with its letter.</summary>
public partial class Overlay : OsdWindow
{
    public static readonly IValueConverter Upper = new UpperConverter();

    public Overlay() => InitializeComponent();

    public void Update(List<AppItem> apps) => Items.ItemsSource = apps.Where(a => a.Letter != null).ToList();

    private class UpperConverter : IValueConverter
    {
        public object Convert(object? value, Type type, object? parameter, CultureInfo culture) => $"{value}".ToUpperInvariant();
        public object ConvertBack(object? value, Type type, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}

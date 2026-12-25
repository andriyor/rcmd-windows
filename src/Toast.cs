using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Rcmd;

/// <summary>A short message, such as "E → Microsoft Edge".</summary>
public class Toast : OsdWindow
{
    private readonly Image icon = new() { Width = 28, Height = 28, Margin = new(0, 0, 12, 0) };
    private readonly TextBlock text = new() { Foreground = Brushes.White, FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1.5) };

    public Toast()
    {
        Title = "rcmd message";
        Height01 = 0.8;
        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x20, 0x22, 0x26)),
            CornerRadius = new(10),
            Padding = new(18, 12, 18, 12),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, text } },
        };
        timer.Tick += (_, _) => { timer.Stop(); Hide(); };
    }

    public void Show(string message, ImageSource? image)
    {
        text.Text = message;
        icon.Source = image;
        icon.Visibility = image == null ? Visibility.Collapsed : Visibility.Visible;
        ShowOnActiveMonitor();
        timer.Stop();
        timer.Start();
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Rcmd;

/// <summary>Apps with their letters, which can be changed in place. Used by the popup and the settings.</summary>
public partial class AppList : UserControl
{
    public static readonly (WhenFocused? Value, string Text)[] Actions =
    [
        (WhenFocused.Adaptive, "Next window, or hide if there is only one"),
        (WhenFocused.CycleApps, "Next app with the same letter"),
        (WhenFocused.CycleWindows, "Next window of the same app"),
        (WhenFocused.Hide, "Hide the app"),
        (WhenFocused.None, "Do nothing"),
    ];

    private Button? capturing; // the letter button waiting for a key

    public Controller Controller { get; set; } = null!;
    /// <summary>Show which apps are not running.</summary>
    public bool ShowState { get; set; }
    public bool Capturing => capturing != null;
    public event Action<AppItem>? Opened;
    public event Action? CapturingChanged;

    public AppList()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => Capture(null);
    }

    public void Update(IEnumerable<AppItem> apps)
    {
        capturing = null;
        var list = apps.ToList();
        // The same apps: replace the lines in place, so the list does not jump
        if (List.ItemsSource is System.Collections.ObjectModel.ObservableCollection<AppItem> old && old.Count == list.Count)
        {
            for (int i = 0; i < list.Count; i++)
                if (old[i] != list[i]) old[i] = list[i];
        }
        else List.ItemsSource = new System.Collections.ObjectModel.ObservableCollection<AppItem>(list);
        CapturingChanged?.Invoke();
    }

    private static AppItem ItemOf(object sender) => (AppItem)((FrameworkElement)sender).DataContext;

    private void OnRowClick(object sender, MouseButtonEventArgs e) => Opened?.Invoke(ItemOf(sender));
    private void OnRemove(object sender, RoutedEventArgs e) => Controller.Unassign(ItemOf(sender).Letter!.Value);

    private void OnAction(object sender, RoutedEventArgs e)
    {
        var item = ItemOf(sender);
        var menu = new ContextMenu { PlacementTarget = (Button)sender, Placement = PlacementMode.Bottom };
        foreach (var (value, text) in Actions.Prepend((null, "Same as in the settings")))
        {
            var entry = new MenuItem { Header = text, IsCheckable = true, IsChecked = item.Action == value };
            entry.Click += (_, _) => Controller.SetAction(item.Letter!.Value, value);
            menu.Items.Add(entry);
        }
        menu.IsOpen = true;
    }

    // ---- Letters ----

    private void OnLetterLoaded(object sender, RoutedEventArgs e) => ShowLetter((Button)sender);
    private void OnLetterChanged(object sender, DependencyPropertyChangedEventArgs e) => ShowLetter((Button)sender);

    private void ShowLetter(Button button)
    {
        if (button.DataContext is not AppItem item) return; // the line is going away
        button.Content = button == capturing ? "…" : item.Letter is char c ? char.ToUpper(c).ToString() : "+";
        // Assigned letters stand out from automatic ones
        if (item.Assigned) button.SetResourceReference(StyleProperty, "AccentButtonStyle");
        else button.ClearValue(StyleProperty);
    }

    private void OnLetter(object sender, RoutedEventArgs e) => Capture(sender == capturing ? null : (Button)sender);

    private void Capture(Button? button)
    {
        var old = capturing;
        capturing = button;
        if (old != null) ShowLetter(old);
        if (button != null)
        {
            ShowLetter(button);
            button.Focus();
        }
        CapturingChanged?.Invoke();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (capturing == null) return;
        var item = ItemOf(capturing);
        e.Handled = true;
        if (e.Key is >= Key.A and <= Key.Z)
        {
            Capture(null);
            Controller.Assign((char)('a' + (e.Key - Key.A)), item);
        }
        else if (e.Key is Key.Back or Key.Delete)
        {
            Capture(null);
            if (item.Assigned) Controller.Unassign(item.Letter!.Value);
        }
        else if (e.Key == Key.Escape) Capture(null);
    }
}

using System.Drawing;
using System.Drawing.Imaging;
using Forms = System.Windows.Forms;

namespace Rcmd;

public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon icon = new();
    private readonly Forms.ToolStripMenuItem pause = new("Pause");
    private readonly Controller controller;
    private bool? shownEnabled;

    public event Action? Clicked, SettingsRequested, ExitRequested;

    public TrayIcon(Controller controller)
    {
        this.controller = controller;
        pause.Click += (_, _) => controller.Change(s => s.Enabled = !s.Enabled);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(pause);
        menu.Items.Add("Settings", null, (_, _) => SettingsRequested?.Invoke());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitRequested?.Invoke());
        icon.ContextMenuStrip = menu;
        icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Clicked?.Invoke(); };
        controller.Changed += Update;
        Update();
        icon.Visible = true;
    }

    private void Update()
    {
        bool on = controller.Settings.Enabled;
        if (on == shownEnabled) return;
        shownEnabled = on;
        pause.Checked = !on;
        icon.Text = on ? "rcmd: hold the trigger and press a letter" : "rcmd (paused)";
        var old = icon.Icon;
        icon.Icon = Draw(on);
        old?.Dispose();
    }

    // The app's own icon, grey while paused
    private static Icon Draw(bool on)
    {
        using var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/rcmd;component/rcmd.ico")).Stream;
        var color = new Icon(stream, Forms.SystemInformation.SmallIconSize);
        if (on) return color;

        using (color)
        using (var source = color.ToBitmap())
        using (var grey = new Bitmap(source.Width, source.Height))
        {
            using (var g = Graphics.FromImage(grey))
            using (var attributes = new ImageAttributes())
            {
                // Every channel becomes the brightness
                float[] r = [0.3f, 0.3f, 0.3f, 0, 0], gr = [0.59f, 0.59f, 0.59f, 0, 0], b = [0.11f, 0.11f, 0.11f, 0, 0];
                attributes.SetColorMatrix(new ColorMatrix([r, gr, b, [0, 0, 0, 1, 0], [0, 0, 0, 0, 1]]));
                g.DrawImage(source, new Rectangle(0, 0, grey.Width, grey.Height), 0, 0, source.Width, source.Height,
                    GraphicsUnit.Pixel, attributes);
            }
            nint handle = grey.GetHicon();
            try
            {
                using var borrowed = Icon.FromHandle(handle);
                return (Icon)borrowed.Clone(); // a copy that owns its handle
            }
            finally { Native.DestroyIcon(handle); }
        }
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
    }
}

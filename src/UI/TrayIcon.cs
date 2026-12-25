using System.Drawing;
using System.Drawing.Drawing2D;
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

    // A key with an R, grey while paused: readable on light and dark taskbars
    private static Icon Draw(bool on)
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            using var shape = new GraphicsPath();
            foreach (var (x, y, angle) in new[] { (1, 1, 180), (19, 1, 270), (19, 19, 0), (1, 19, 90) })
                shape.AddArc(x, y, 12, 12, angle, 90);
            shape.CloseFigure();
            using var fill = new SolidBrush(on ? Color.FromArgb(61, 142, 233) : Color.FromArgb(128, 128, 128));
            g.FillPath(fill, shape);
            using var font = new Font("Segoe UI", 20, FontStyle.Bold, GraphicsUnit.Pixel);
            using var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("R", font, Brushes.White, new RectangleF(0, 0, 33, 33), centered);
        }
        nint handle = bitmap.GetHicon();
        using var borrowed = Icon.FromHandle(handle);
        var copy = (Icon)borrowed.Clone();
        return copy;
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
    }
}

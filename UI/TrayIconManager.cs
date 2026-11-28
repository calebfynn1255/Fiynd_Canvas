using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using WindowsOpenCanvas.Core;

namespace WindowsOpenCanvas.UI;

internal sealed class TrayIconManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly OpenCanvasManager _manager;
    private readonly Action _showSettings;
    private readonly Action _exitApp;
    private readonly ToolStripMenuItem _toggleItem;

    public TrayIconManager(OpenCanvasManager manager, Action showSettings, Action exitApp)
    {
        _manager = manager;
        _showSettings = showSettings;
        _exitApp = exitApp;

        var menu = new ContextMenuStrip();
        _toggleItem = new ToolStripMenuItem("Enable Fiynd Canvas", null, (_, _) =>
        {
            _manager.SetEnabled(!_manager.Settings.Enabled);
        });

        var rescanItem = new ToolStripMenuItem("Rescan Windows", null, (_, _) =>
        {
            _manager.ScanEligibleWindows();
        });

        var settingsItem = new ToolStripMenuItem("Settings...", null, (_, _) => _showSettings());
        var exitItem = new ToolStripMenuItem("Exit & Restore Windows", null, (_, _) => _exitApp());

        menu.Items.Add(_toggleItem);
        menu.Items.Add(rescanItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(settingsItem);
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = CreateCanvasIcon(_manager.Settings.Enabled),
            Text = "Fiynd Canvas",
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => _showSettings();
        _manager.StateChanged += UpdateState;
        UpdateState();
    }

    private void UpdateState()
    {
        bool enabled = _manager.Settings.Enabled;
        _toggleItem.Checked = enabled;
        _toggleItem.Text = enabled ? "Fiynd Canvas: Enabled" : "Fiynd Canvas: Paused";
        _notifyIcon.Text = enabled
            ? "Fiynd Canvas (Active)"
            : "Fiynd Canvas (Paused)";
        _notifyIcon.Icon = CreateCanvasIcon(enabled);
    }

    private static Icon CreateCanvasIcon(bool active)
    {
        try
        {
            var streamInfo = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/fiynd_canvas.ico"));
            if (streamInfo != null)
            {
                using var stream = streamInfo.Stream;
                using var baseIcon = new Icon(stream, new Size(32, 32));
                if (active)
                    return (Icon)baseIcon.Clone();

                // Subtle paused badge in bottom-right corner when paused
                using var bmp = baseIcon.ToBitmap();
                using var g = Graphics.FromImage(bmp);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var bg = new SolidBrush(Color.FromArgb(220, 15, 23, 42));
                using var fg = new SolidBrush(Color.FromArgb(248, 113, 113));
                g.FillEllipse(bg, 18, 18, 13, 13);
                g.FillRectangle(fg, 22, 21, 2, 7);
                g.FillRectangle(fg, 26, 21, 2, 7);
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
        catch
        {
            // Fallback below if resource stream unavailable
        }

        using var fallback = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(fallback))
        {
            g.Clear(Color.Transparent);
            using var b = new SolidBrush(active ? Color.FromArgb(56, 189, 248) : Color.FromArgb(148, 163, 184));
            g.FillRectangle(b, 6, 4, 20, 24);
        }
        return Icon.FromHandle(fallback.GetHicon());
    }

    public void Dispose()
    {
        _manager.StateChanged -= UpdateState;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
    }
}

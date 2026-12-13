using System;
using System.Drawing;
using Forms = System.Windows.Forms;

namespace DeskNotice.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ToolStripMenuItem _openItem;
    private readonly Forms.ToolStripMenuItem _toggleVisibilityItem;
    private readonly Forms.ToolStripMenuItem _toggleTopmostItem;
    private readonly Forms.ToolStripMenuItem _exitItem;
    private readonly Icon _trayIcon;
    private bool _isOverlayVisible = true;
    private bool _disposed;

    public event Action? OpenMainWindowRequested;
    public event Action? ToggleVisibilityRequested;
    public event Action? ToggleTopmostRequested;
    public event Action? ExitRequested;

    public TrayIconService()
    {
        _trayIcon = LoadAppIcon();

        var menu = new Forms.ContextMenuStrip();

        _openItem = new Forms.ToolStripMenuItem();
        _openItem.Font = new Font(_openItem.Font, FontStyle.Bold);
        _openItem.Click += (_, _) => OpenMainWindowRequested?.Invoke();

        _toggleVisibilityItem = new Forms.ToolStripMenuItem
        {
            CheckOnClick = false
        };
        _toggleVisibilityItem.Click += (_, _) => ToggleVisibilityRequested?.Invoke();

        _toggleTopmostItem = new Forms.ToolStripMenuItem
        {
            CheckOnClick = false,
            Checked = true
        };
        _toggleTopmostItem.Click += (_, _) => ToggleTopmostRequested?.Invoke();

        _exitItem = new Forms.ToolStripMenuItem();
        _exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(_openItem);
        menu.Items.Add(_toggleVisibilityItem);
        menu.Items.Add(_toggleTopmostItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(_exitItem);

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = LocalizationManager.Instance.GetString("TrayTooltipDefault"),
            ContextMenuStrip = menu,
            Visible = true
        };

        _notifyIcon.DoubleClick += (_, _) => OpenMainWindowRequested?.Invoke();
        UpdateLocalization();
    }

    public void UpdateLocalization()
    {
        var loc = LocalizationManager.Instance;
        _openItem.Text = loc.GetString("TrayOpenMain");
        _toggleTopmostItem.Text = loc.GetString("TrayAlwaysTopmost");
        _exitItem.Text = loc.GetString("TrayExit");
        UpdateVisibilityState(_isOverlayVisible);
    }

    public void UpdateVisibilityState(bool isOverlayVisible)
    {
        _isOverlayVisible = isOverlayVisible;
        var loc = LocalizationManager.Instance;
        _toggleVisibilityItem.Checked = isOverlayVisible;
        _toggleVisibilityItem.Text = isOverlayVisible
            ? loc.GetString("TrayHideOverlay")
            : loc.GetString("TrayShowOverlay");
        _notifyIcon.Text = isOverlayVisible
            ? loc.GetString("TrayTooltipVisible")
            : loc.GetString("TrayTooltipHidden");
    }

    public void UpdateTopmostState(bool isTopmost)
    {
        _toggleTopmostItem.Checked = isTopmost;
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            var streamInfo = System.Windows.Application.GetResourceStream(
                new Uri("pack://application:,,,/Assets/app.ico"));
            if (streamInfo != null)
            {
                using var stream = streamInfo.Stream;
                return new Icon(stream);
            }
        }
        catch
        {
            // Fallback below if resource stream fails.
        }

        return (Icon)SystemIcons.Application.Clone();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
    }
}

using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace KeyFix.App.Services;

public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Forms.ToolStripMenuItem _enabledItem;
    private readonly Forms.ToolStripMenuItem _quickFixItem;
    private readonly Drawing.Icon _icon;
    private bool _enabled = true;

    public TrayService()
    {
        _icon = LoadIcon();
        _menu = new Forms.ContextMenuStrip
        {
            RightToLeft = Forms.RightToLeft.Yes,
            Font = new Drawing.Font("Segoe UI", 9.2f),
            ShowImageMargin = false
        };

        _enabledItem = CreateItem("غیرفعال کردن KeyFix");
        _enabledItem.Click += (_, _) => ToggleRequested?.Invoke(this, EventArgs.Empty);
        _quickFixItem = CreateItem("اصلاح سریع");
        _quickFixItem.Click += (_, _) => QuickFixRequested?.Invoke(this, EventArgs.Empty);
        var openItem = CreateItem("باز کردن KeyFix");
        openItem.Font = new Drawing.Font(_menu.Font, Drawing.FontStyle.Bold);
        openItem.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        var settingsItem = CreateItem("تنظیمات");
        settingsItem.Click += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);
        var lastFixItem = CreateItem("مشاهده آخرین اصلاح");
        lastFixItem.Click += (_, _) => LastFixRequested?.Invoke(this, EventArgs.Empty);
        var adminItem = CreateItem("راه‌اندازی مجدد به‌عنوان مدیر");
        adminItem.Click += (_, _) => RunAsAdminRequested?.Invoke(this, EventArgs.Empty);
        var exitItem = CreateItem("خروج");
        exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        _menu.Items.AddRange(new Forms.ToolStripItem[]
        {
            _enabledItem,
            new Forms.ToolStripSeparator(),
            openItem,
            _quickFixItem,
            settingsItem,
            lastFixItem,
            new Forms.ToolStripSeparator(),
            adminItem,
            exitItem
        });

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _icon,
            Text = "KeyFix — فعال",
            Visible = true,
            ContextMenuStrip = _menu
        };
        _notifyIcon.DoubleClick += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        _notifyIcon.BalloonTipClicked += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
    }

    public event EventHandler? ToggleRequested;
    public event EventHandler? QuickFixRequested;
    public event EventHandler? OpenRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler? LastFixRequested;
    public event EventHandler? RunAsAdminRequested;
    public event EventHandler? ExitRequested;

    public void UpdateState(bool enabled)
    {
        _enabled = enabled;
        _enabledItem.Text = enabled ? "غیرفعال کردن KeyFix" : "فعال کردن KeyFix";
        _enabledItem.Checked = enabled;
        _quickFixItem.Enabled = enabled;
        _notifyIcon.Text = enabled ? "KeyFix — فعال" : "KeyFix — غیرفعال";
    }

    public void ShowInfo(string title, string message) =>
        ShowBalloon(title, message, Forms.ToolTipIcon.Info);

    public void ShowWarning(string title, string message) =>
        ShowBalloon(title, message, Forms.ToolTipIcon.Warning);

    public void ShowError(string title, string message) =>
        ShowBalloon(title, message, Forms.ToolTipIcon.Error);

    private void ShowBalloon(string title, string message, Forms.ToolTipIcon icon)
    {
        try
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = message;
            _notifyIcon.BalloonTipIcon = icon;
            _notifyIcon.ShowBalloonTip(3500);
        }
        catch
        {
            // Notifications can be disabled by the OS; ignore.
        }
    }

    private static Forms.ToolStripMenuItem CreateItem(string text) => new(text)
    {
        AutoSize = false,
        Width = 250,
        Height = 30,
        TextAlign = Drawing.ContentAlignment.MiddleRight,
        Padding = new Forms.Padding(6, 0, 6, 0)
    };

    private static Drawing.Icon LoadIcon()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exe))
            {
                var extracted = Drawing.Icon.ExtractAssociatedIcon(exe);
                if (extracted is not null) return extracted;
            }
        }
        catch
        {
            // fall through
        }

        return (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
    }

    public void Dispose()
    {
        try
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _menu.Dispose();
            _icon.Dispose();
        }
        catch
        {
            // ignored
        }
    }
}

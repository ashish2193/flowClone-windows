using System.Drawing;
using System.Windows;
using FlowClone.Core;
using FlowClone.Diagnostics;
using Application = System.Windows.Application;
using Forms = System.Windows.Forms;

namespace FlowClone.UI;

public sealed class TrayService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _dictateItem;
    private readonly Forms.ToolStripMenuItem _settingsItem;
    private bool _disposed;

    public TrayService()
    {
        _icon = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "FlowClone — hold Right Alt to dictate",
            Visible = true,
        };

        var menu = new Forms.ContextMenuStrip();
        _dictateItem = new Forms.ToolStripMenuItem("Start dictation", null, (_, _) => ToggleRequested?.Invoke());
        _settingsItem = new Forms.ToolStripMenuItem("Settings…", null, (_, _) => SettingsRequested?.Invoke());
        menu.Items.Add(_dictateItem);
        menu.Items.Add(_settingsItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Quit FlowClone", null, (_, _) => QuitRequested?.Invoke()));

        _icon.ContextMenuStrip = menu;
        _icon.DoubleClick += (_, _) => SettingsRequested?.Invoke();
    }

    public event Action? ToggleRequested;

    public event Action? SettingsRequested;

    public event Action? QuitRequested;

    public void SetState(DictationState state)
    {
        switch (state)
        {
            case DictationState.Recording:
                _dictateItem.Text = "Stop dictation";
                _icon.Text = "FlowClone — recording…";
                break;
            case DictationState.Processing:
                _dictateItem.Text = "Stop dictation";
                _icon.Text = "FlowClone — transcribing…";
                break;
            default:
                _dictateItem.Text = "Start dictation";
                _icon.Text = "FlowClone — hold the shortcut to dictate";
                break;
        }
    }

    public void ShowBalloon(string title, string message)
    {
        try
        {
            _icon.BalloonTipTitle = title;
            _icon.BalloonTipText = message;
            _icon.ShowBalloonTip(4000);
        }
        catch
        {
            // Notifications are best effort.
        }
    }

    private static Icon LoadIcon()
    {
        try
        {
            var resource = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (resource?.Stream is { } stream)
            {
                return new Icon(stream);
            }
        }
        catch (Exception ex)
        {
            SafeLog.Warn("Tray icon could not be loaded: " + ex.GetType().Name);
        }

        return SystemIcons.Application;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _icon.Visible = false;
        _icon.Dispose();
    }
}

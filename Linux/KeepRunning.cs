using Avalonia.Platform;
using Tmds.DBus.Protocol;

namespace KillerFamily.Shell;

/// <summary>
/// Closing the window can leave the app running, so reminders still arrive. Desktops with a tray then show an icon.
/// Plain GNOME has no tray, so there the way back is opening the app again, which reaches the running one, or clicking
/// a reminder's notification.
/// </summary>
internal sealed partial class CloseToTray
{
    private const string Service = "org.freedesktop.Notifications", Root = "/org/freedesktop/Notifications";
    private Window _window = null!;
    private string _appName = "";
    private Func<string, string> _loc = null!;
    private Func<bool> _isEnabled = null!;
    private TrayIcon? _icon;
    private bool _exiting, _listening, _markup;
    private uint _shown;

    internal static CloseToTray Attach(Window window, string appName, Func<string, string> loc, Func<bool> isEnabled, Func<Avalonia.Controls.Control>? brand = null)
    {
        var tray = new CloseToTray { _window = window, _appName = appName, _loc = loc, _isEnabled = isEnabled };
        window.Closed += (_, _) => tray.HideIcon();
        return tray;
    }
    internal static Avalonia.Controls.Control Brand(Avalonia.Controls.Control icon, string lead, string accent) => icon;

    /// <summary>Puts the window away instead of closing it when the setting is on. Call it first in OnClosing.</summary>
    internal bool KeepRunning(System.ComponentModel.CancelEventArgs e)
    {
        if (_exiting || !_isEnabled() || e is WindowClosingEventArgs { CloseReason: WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown }) return false;
        e.Cancel = true;
        if (AskingDialog() is { } dialog) { dialog.Activate(); return true; }
        // Wayland wants a window's menus gone before the window.
        KillerFamily.Compat.ContextMenu.CloseOn(_window);
        Popup.CloseOn(_window);
        Killendar.Controls.OpenTips.CloseOn(_window);
        _window.Hide();
        ShowIcon();
        return true;
    }

    internal void ShowWindow()
    {
        if (!_window.IsVisible) _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        (AskingDialog() ?? _window).Activate();
    }

    /// <summary>Exit on the icon, or on the app's launcher entry: the window comes back and closes the normal way, so it can still ask about a draft.</summary>
    internal void Exit()
    {
        ShowWindow();
        if (AskingDialog() is { } dialog) { dialog.Activate(); return; }
        _exiting = true;
        _window.Close();
        _exiting = false;   // still here only when the draft was kept
    }

    /// <summary>A dialog waiting for an answer. A desktop can close the window behind it, which would put the dialog away unanswered.</summary>
    private Avalonia.Controls.Window? AskingDialog() => _window.OwnedWindows.LastOrDefault(w => w.IsVisible);

    // ---- The icon. It comes the first time the window goes away and stays until the app ends: Ubuntu's tray keeps
    // showing an icon that was taken back, so a new one each time would pile up. ----
    private void ShowIcon()
    {
        try
        {
            string openText = string.Format(_loc("Str_Tray_Open"), _appName), exitText = _loc("Str_Tray_Exit");
            if (_icon != null)
            {
                if (_icon.Menu is { Items: [NativeMenuItem first, NativeMenuItem last] }) (first.Header, last.Header) = (openText, exitText);   // the language can have changed
                return;
            }
            NativeMenuItem open = new(openText), exit = new(exitText);
            open.Click += (_, _) => ShowWindow();
            exit.Click += (_, _) => Exit();
            using var picture = AssetLoader.Open(new Uri("avares://Killendar/Resources/kd-icon.png"));
            _icon = new TrayIcon { Icon = new WindowIcon(picture), ToolTipText = _appName, Menu = new NativeMenu { Items = { open, exit } } };
            _icon.Clicked += (_, _) => ShowWindow();
            TrayIcon.SetIcons(Application.Current!, [_icon]);   // it reaches the desktop only as the application's own icon
        }
        catch { HideIcon(); }   // no session bus: opening the app again is the way back
    }
    private void HideIcon()
    {
        var icon = _icon;
        _icon = null;
        if (icon == null) return;
        Application.Current?.ClearValue(TrayIcon.IconsProperty);
        icon.Dispose();
    }

    // ---- Notifications ----
    /// <summary>Shows a notification unless the window is in front. Clicking it brings the window back. A newer one takes the place of the last.</summary>
    internal bool Notify(string title, string text)
    {
        if (_window is { IsVisible: true, IsActive: true }) return false;
        _ = Send(title, text);
        return true;
    }

    private async Task Send(string title, string text)
    {
        try
        {
            var bus = DBusConnection.Session;
            await bus.ConnectAsync();
            if (!_listening)
            {
                _listening = true;
                await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Interface = Service, Path = Root, Member = "ActionInvoked" },
                    static (m, _) => m.GetBodyReader().ReadUInt32(),
                    (Exception? lost, uint id, object? _, object? _) => { if (lost == null && id == _shown) Avalonia.Threading.Dispatcher.UIThread.Post(ShowWindow); }, null, null, false, ObserverFlags.None);
                _markup = (await bus.CallMethodAsync(Capabilities(bus), static (m, _) => m.GetBodyReader().ReadArrayOfString(), null)).Contains("body-markup");
            }
            // Where the body may hold markup, an appointment's own < and & are text.
            string body = _markup ? text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;") : text;
            _shown = await bus.CallMethodAsync(Message(bus, title, body), static (m, _) => m.GetBodyReader().ReadUInt32(), null);
        }
        catch { }   // no session bus or nothing showing notifications: the reminders window is still there

        static MessageBuffer Capabilities(DBusConnection bus)
        {
            using var w = bus.GetMessageWriter();
            w.WriteMethodCallHeader(Service, Root, Service, "GetCapabilities", null, MessageFlags.None);
            return w.CreateMessage();
        }
    }

    private MessageBuffer Message(DBusConnection bus, string title, string body)
    {
        using var w = bus.GetMessageWriter();
        w.WriteMethodCallHeader(Service, Root, Service, "Notify", "susssasa{sv}i", MessageFlags.None);
        w.WriteString(_appName);
        w.WriteUInt32(_shown);
        w.WriteString("killendar");
        w.WriteString(title);
        w.WriteString(body);
        w.WriteArray(new[] { "default", string.Format(_loc("Str_Tray_Open"), _appName) });
        w.WriteDictionary(new Dictionary<string, VariantValue> { ["desktop-entry"] = "Killendar", ["category"] = "x-calendar.reminder", ["sound-name"] = "alarm-clock-elapsed" });
        w.WriteInt32(-1);
        return w.CreateMessage();
    }
}

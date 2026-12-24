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
    private KeptTrayIcon _icon = null!;
    private bool _exiting, _listening, _markup, _hasIcon;
    private uint _shown;
    /// <summary>What the icon's Exit does, for a window with something to settle before <see cref="Exit"/>.</summary>
    internal Action? ExitPicked { get; set; }

    internal static CloseToTray Attach(Window window, string appName, Func<string, string> loc, Func<bool> isEnabled, Func<Avalonia.Controls.Control>? brand = null)
    {
        var tray = new CloseToTray { _window = window, _appName = appName, _loc = loc, _isEnabled = isEnabled };
        // The pictures of the Windows tray card's Open and Exit tiles.
        tray._icon = new(appName, new Uri("avares://Killendar/Resources/kd-icon.png"), tray.ShowWindow, () => (tray.ExitPicked ?? tray.Exit)(),
            openGlyph: char.ConvertFromUtf32(0xE8A7), exitGlyph: char.ConvertFromUtf32(0xE7E8));
        // The icon stays while the window is open, so its menu follows a language change there too.
        void Relabel() { if (tray._hasIcon) tray.ShowIcon(); }
        Killendar.Services.LocaleManager.LocaleChanged += Relabel;
        window.Closed += (_, _) => { Killendar.Services.LocaleManager.LocaleChanged -= Relabel; tray._icon.Remove(); };
        return tray;
    }
    private void ShowIcon() => _hasIcon = _icon.Show(string.Format(_loc("Str_Tray_Open"), _appName), _loc("Str_Tray_Exit"));
    internal static Avalonia.Controls.Control Brand(Avalonia.Controls.Control icon, string lead, string accent) => icon;

    /// <summary>Puts the window away instead of closing it when the setting is on.</summary>
    internal bool KeepRunning(System.ComponentModel.CancelEventArgs e)
    {
        if (_exiting || e.Cancel || !_isEnabled() || e is WindowClosingEventArgs { CloseReason: WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown }) return false;
        e.Cancel = true;
        if (AskingDialog() is { } dialog) { dialog.Activate(); return true; }
        _window.CloseWhatHangsOnIt();
        _window.Hide();
        ShowIcon();   // without a tray, opening the app again is the way back
        return true;
    }

    internal void ShowWindow() => ShowWindow(Killendar.App.OnWayland);

    /// <summary>X11 desktops restore a minimized window themselves when it is activated, with the size it had. Told
    /// "normal" first, they give a tiled window its old size back.
    /// Wayland has no request for an app to bring back its own minimized window, and never tells the app its
    /// window was minimized: the window still reads Normal and is only no longer active. A window shown afresh comes up,
    /// so there one that isn't active is put away and shown again. Its state is set first, while it is still shown, so
    /// a window that started minimized counts it as its first restore.</summary>
    internal void ShowWindow(bool wayland)
    {
        bool away = !_window.IsVisible;
        bool minimized = !away && (_window.WindowState == WindowState.Minimized || (wayland && !_window.IsActive));
        var before = Killendar.Controls.WindowPlacement.IsMaximized(_window) ? WindowState.Maximized : WindowState.Normal;
        if (away) _window.Show();
        if (wayland || away) Restore();
        if (minimized && wayland && AskingDialog() == null)   // a waiting dialog would lose the window it belongs to
        {
            var state = _window.WindowState;   // a window shown afresh on Wayland comes up Normal
            _window.Hide();
            _window.Show();
            if (_window.WindowState != state) _window.WindowState = state;
        }
        (AskingDialog() ?? _window).Activate();
        if (_window.WindowState == WindowState.Minimized)   // a desktop can refuse, and then the app does it after all
            Avalonia.Threading.DispatcherTimer.RunOnce(Restore, TimeSpan.FromSeconds(0.5));

        // Told "normal", X11 would unmaximize it for good.
        void Restore() { if (_window.IsVisible && _window.WindowState == WindowState.Minimized) _window.WindowState = before; }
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
    internal Avalonia.Controls.Window? AskingDialog() => _window.OwnedWindows.LastOrDefault(w => w.IsVisible);

    // ---- Notifications ----
    /// <summary>
    /// Shows a notification, also while the window is in front: Linux has no system sound to play, so the
    /// notification's own sound is the only one a reminder makes. Clicking it brings the window back. A newer
    /// one takes the place of the last.
    /// </summary>
    internal bool Notify(string title, string text)
    {
        _ = Send(title, text);
        return true;
    }

    // One at a time, so a second reminder replaces the first instead of arriving beside it before the
    // first one's number is known.
    private readonly SemaphoreSlim _sending = new(1, 1);
    private bool _capable;

    private async Task Send(string title, string text)
    {
        await _sending.WaitAsync();
        try
        {
            var bus = DBusConnection.Session;
            await bus.ConnectAsync();
            if (!_listening)
            {
                await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Interface = Service, Path = Root, Member = "ActionInvoked" },
                    static (Message message, object? _) => message.GetBodyReader().ReadUInt32(),
                    (Notification<uint> clicked) => { if (clicked.HasValue && clicked.Value == _shown) Avalonia.Threading.Dispatcher.UIThread.Post(ShowWindow); },
                    emitOnCapturedContext: false);
                _listening = true;
            }
            // Asked again until it answers: a notification service can start after Killendar does.
            if (!_capable)
            {
                _markup = (await bus.CallMethodAsync(Capabilities(bus), static (m, _) => m.GetBodyReader().ReadArrayOfString(), null)).Contains("body-markup");
                _capable = true;
            }
            // Where the body may hold markup, an appointment's own < and & are text.
            string body = _markup ? text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;") : text;
            _shown = await bus.CallMethodAsync(Message(bus, title, body), static (m, _) => m.GetBodyReader().ReadUInt32(), null);
        }
        catch { }   // no session bus or nothing showing notifications: the reminders window is still there
        finally { _sending.Release(); }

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

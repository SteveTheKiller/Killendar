using Tmds.DBus.Protocol;

namespace Killendar;

/// <summary>Says when the desktop locks its screen. Each desktop announces it in its own way, so all of them are heard:
/// its screen saver's ActiveChanged on the user's bus, and the login manager's Lock for this session.</summary>
internal static class ScreenLock
{
    private static bool _watching;
    /// <summary>Runs on the window's thread. One lock can arrive more than once.</summary>
    internal static event Action? Locked;

    internal static void Watch()
    {
        if (_watching) return;
        _watching = true;
        _ = Savers();
        _ = Session();
    }

    private static void Tell() => Avalonia.Threading.Dispatcher.UIThread.Post(() => Locked?.Invoke());

    private static async Task Savers()
    {
        try
        {
            var bus = DBusConnection.Session;
            await bus.ConnectAsync();
            foreach (string saver in new[] { "org.freedesktop.ScreenSaver", "org.gnome.ScreenSaver", "org.cinnamon.ScreenSaver", "org.mate.ScreenSaver", "org.xfce.ScreenSaver" })
                await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Interface = saver, Member = "ActiveChanged" },
                    static (Message message, object? _) => message.GetBodyReader().ReadBool(),
                    static (Notification<bool> on) => { if (on.HasValue && on.Value) Tell(); },
                    emitOnCapturedContext: false);
        }
        catch { }   // no session bus: only the idle time locks
    }

    private static async Task Session()
    {
        try
        {
            if (Environment.GetEnvironmentVariable("XDG_SESSION_ID") is not { Length: > 0 } id) return;
            var bus = DBusConnection.System;
            await bus.ConnectAsync();
            string path = await bus.CallMethodAsync(Find(bus, id), static (m, _) => m.GetBodyReader().ReadObjectPathAsString(), null);
            await bus.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Sender = Login, Path = path, Interface = Login + ".Session", Member = "Lock" },
                static (Message _, object? _) => true,
                static (Notification<bool> locked) => { if (locked.HasValue) Tell(); },
                emitOnCapturedContext: false);
        }
        catch { }   // no login manager

        static MessageBuffer Find(DBusConnection bus, string id)
        {
            using var w = bus.GetMessageWriter();
            w.WriteMethodCallHeader(Login, "/org/freedesktop/login1", Login + ".Manager", "GetSession", "s", MessageFlags.None);
            w.WriteString(id);
            return w.CreateMessage();
        }
    }
    private const string Login = "org.freedesktop.login1";
}

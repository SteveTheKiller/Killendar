using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Killendar;

/// <summary>Wayland has no request for a window to come forward or to stay on top. It does keep a window above its parent, and takes a
/// new parent at any time, without moving the keyboard.</summary>
internal static class InFront
{
    /// <summary>Tells the desktop which window this one belongs to.</summary>
    internal static Action<Window, Window?> SetParent = (window, parent) => { if (window.PlatformImpl is IWindowImpl one) Tell(one, parent?.PlatformImpl as IWindowImpl); };

    // Avalonia only sets a parent before a window is shown, and keeps this from apps.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "SetParent")]
    private static extern void Tell(IWindowImpl window, IWindowImpl? parent);

    /// <summary>Brings an open window in front of another one that is being used. X11 has windows that stay on top and doesn't need this.
    /// Wayland doesn't say that a window is minimized, only that it isn't active, and then this one would go away with it.</summary>
    internal static void Of(Window window, Window other)
    {
        if (!App.OnWayland || !window.IsVisible || !other.IsActive || other.OwnedWindows.Any(dialog => dialog.IsVisible)) return;   // it could cover the question
        SetParent(window, other);
        // Only for a moment, because a window hides with its parent when that is minimized. It stays in front after this. The desktop
        // needs time in between, or it sees both at once and does nothing.
        DispatcherTimer.RunOnce(() => { if (window.IsVisible) SetParent(window, null); }, TimeSpan.FromSeconds(0.5));
    }
}

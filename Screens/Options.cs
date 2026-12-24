using System.Globalization;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>The engine's settings as switches and numbers. The names are the Windows app's where it
    /// has the same setting.</summary>
    internal static class Options
    {
        internal static bool Is(string name, bool otherwise = false) => Settings.Get(name) is { Length: > 0 } value ? value == "1" : otherwise;
        internal static void Set(string name, bool on) => Settings.Set(name, on ? "1" : "0");

        internal static int Number(string name, int otherwise) =>
            int.TryParse(Settings.Get(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : otherwise;

        internal static void Set(string name, int value) => Settings.Set(name, value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>When an open Killendar with a password has to lock itself. One without a password never does.</summary>
    internal sealed class LockRules(Func<bool> hasPassword, Func<DateTimeOffset> now)
    {
        internal const string OnScreenLock = "LockWithScreen", AfterMinutes = "LockMinutes";

        /// <summary>Minutes in another app; 0 is at once and -1 is never.</summary>
        internal static readonly int[] Choices = [0, 1, 5, 15, 60, -1];

        private DateTimeOffset? _left;

        internal static int Minutes => Options.Number(AfterMinutes, 5);

        private const int ToPick = 5;   // minutes to choose a place for a file, where the rule is at once
        private int _allowed;

        /// <summary>The system's picker, which this app asked for, is what covers it.</summary>
        internal bool IsPicking { get; set; }

        /// <summary>The app went to the background. True when it has to lock right now.</summary>
        internal bool Left()
        {
            (_left, _allowed) = (now(), IsPicking && Minutes == 0 ? ToPick : Minutes);
            return hasPassword() && _allowed == 0;
        }

        /// <summary>The app is back. True when it was gone for too long.</summary>
        internal bool Returned()
        {
            // A clock set back while the app was away proves nothing about how long that was.
            bool late = _left is { } left && _allowed >= 0 && (now() - left >= TimeSpan.FromMinutes(_allowed) || now() < left);
            _left = null;
            return hasPassword() && late;
        }

        internal bool ScreenLocked() => hasPassword() && Options.Is(OnScreenLock, true);
    }
}

using System;
using System.IO;
using KillerFamily.Deployment;
using Microsoft.Win32;

namespace Killendar.Services
{
    /// <summary>
    /// Killendar can be installed for one account and for everyone at once. The account's key, its start with Windows and its
    /// desktop icon exist once for both, so removing a copy takes only what belongs to that one.
    /// </summary>
    internal static class OtherCopy
    {
        private static readonly string[] Marks = ["Installed", "InstallPath", "Version"];

        /// <summary>Takes an install's marks out of the app's key, and the key when nothing else is in it.</summary>
        internal static void RemoveMarks(RegistryKey hive, string path)
        {
            using (var key = hive.OpenSubKey(path, writable: true))
            {
                if (key == null) return;
                foreach (string mark in Marks) key.DeleteValue(mark, throwOnMissingValue: false);
                if (key.ValueCount > 0 || key.SubKeyCount > 0) return;
            }
            hive.DeleteSubKey(path, throwOnMissingSubKey: false);
        }

        /// <summary>Ends the start with Windows when it starts this program. Another copy's stays.</summary>
        internal static void StopStarting(string appName, string exe)
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegistration.RunKeyPath, writable: true);
            if (key?.GetValue(appName) is string command && Starts(command, exe)) key.DeleteValue(appName, throwOnMissingValue: false);
        }

        private static bool Starts(string command, string exe)
        {
            command = command.Trim();
            foreach (string program in new[] { "\"" + exe + "\"", exe })
                if (command.StartsWith(program, StringComparison.OrdinalIgnoreCase)
                    && (command.Length == program.Length || command[program.Length] == ' ')) return true;
            return false;
        }

        /// <summary>Whether an uninstall takes the desktop icon along. Both copies use the same name for it, so while the other
        /// one is installed, an icon that opens something else, or can't be read, stays.</summary>
        internal static bool IconGoes(string? opens, string exe, bool otherInstalled)
            => !otherInstalled || AllUsersInstall.PerUserOwnsDesktopLink(opens, exe);

        /// <summary>Removes one of two copies, and lets its desktop icon open the one that stays.</summary>
        internal static bool Replace(string icon, string goes, string stays, Func<string, string?> target,
            Func<bool> remove, Action<string, string> createShortcut)
        {
            bool its = AllUsersInstall.PerUserOwnsDesktopLink(target(icon), goes);
            if (!remove()) return false;
            if (its) createShortcut(icon, stays);
            return true;
        }
    }
}

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Killendar.Services
{
    /// <summary>
    /// Windows shell integration for the calendar extension.
    ///
    /// Killendar owns that extension: there is no existing default action to displace, no UserChoice
    /// hash to forge, and no question of whether taking the open verb changes what a double-click
    /// does. So it registers under HKCU only, without elevation, best-effort, on every launch, so
    /// the association follows the exe if it moves.
    /// </summary>
    internal static class FileAssociations
    {
        internal const string ProgId      = "Killendar.Killendar";
        internal const string IcsProgId   = "Killendar.iCalendar";
        internal const string DisplayName = "Killendar";

        private static string ExePath => Process.GetCurrentProcess().MainModule!.FileName;

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
        private const uint SHCNE_ASSOCCHANGED = 0x08000000;
        private const uint SHCNF_IDLIST       = 0x0000;

        /// <summary>Registers the extension under HKCU. Best-effort: a failure costs the double-click
        /// convenience, never the ability to open a Killendar from inside the app.</summary>
        internal static void Register() => Register(Registry.CurrentUser, ExePath,
            App.IsPortable() ? Path.Combine(AppPaths.LocalData, DisplayName) : Path.GetDirectoryName(ExePath));

        /// <summary>The page with the calendar on it, for .kcal and .ics.</summary>
        internal const string IconFile = "kd-calendar.ico";

        /// <summary>What DefaultIcon says. Explorer needs a file, so the picture is written out: beside an installed copy,
        /// where the uninstall takes it along, and among the user's own app data for a portable one.</summary>
        private static string IconFor(string exe, string? folder)
        {
            try
            {
                if (folder == null) return exe + ",0";
                using var picture = System.Windows.Application.GetResourceStream(
                    new Uri("pack://application:,,,/Killendar;component/Resources/" + IconFile)).Stream;
                using var bytes = new MemoryStream();
                picture.CopyTo(bytes);
                string path = Path.Combine(folder, IconFile);
                // Explorer may be reading it, and this runs at every start.
                if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes.ToArray()))
                {
                    Directory.CreateDirectory(folder);
                    File.WriteAllBytes(path, bytes.ToArray());
                }
                return path + ",0";
            }
            catch { return exe + ",0"; }   // the program's own icon, as before
        }

        /// <param name="iconFolder">Where the calendar files' icon is kept. The program's own stands in without one.</param>
        internal static void Register(RegistryKey root, string exe, string? iconFolder = null)
        {
            try
            {
                using (var k = root.CreateSubKey(@"Software\Classes\" + EventStore.Extension))
                    k.SetValue("", ProgId);
                using (var k = root.CreateSubKey(@"Software\Classes\" + ProgId))
                {
                    k.SetValue("", DisplayName);
                    k.SetValue("FriendlyTypeName", DisplayName);
                }
                string icon = IconFor(exe, iconFolder);
                using (var k = root.CreateSubKey(@"Software\Classes\" + ProgId + @"\DefaultIcon"))
                    k.SetValue("", icon);
                using (var k = root.CreateSubKey(@"Software\Classes\" + ProgId + @"\shell\open"))
                    k.SetValue("FriendlyAppName", DisplayName);
                using (var k = root.CreateSubKey(@"Software\Classes\" + ProgId + @"\shell\open\command"))
                    k.SetValue("", "\"" + exe + "\" \"%1\"");

                // iCalendar is a shared format, so advertise Killendar in Open With without
                // replacing the user's existing default calendar app.
                using (var k = root.CreateSubKey(@"Software\Classes\" + IcsProgId))
                {
                    k.SetValue("", "iCalendar File");
                    k.SetValue("FriendlyTypeName", "iCalendar File");
                }
                using (var k = root.CreateSubKey(@"Software\Classes\" + IcsProgId + @"\DefaultIcon"))
                    k.SetValue("", icon);
                using (var k = root.CreateSubKey(@"Software\Classes\" + IcsProgId + @"\shell\open"))
                    k.SetValue("FriendlyAppName", DisplayName);
                using (var k = root.CreateSubKey(@"Software\Classes\" + IcsProgId + @"\shell\open\command"))
                    k.SetValue("", "\"" + exe + "\" \"%1\"");
                using (var k = root.CreateSubKey(@"Software\Classes\.ics\OpenWithProgids"))
                    k.SetValue(IcsProgId, Array.Empty<byte>(), RegistryValueKind.None);
                using (var k = root.CreateSubKey(@"Software\Classes\Applications\Killendar.exe"))
                    k.SetValue("FriendlyAppName", DisplayName);
                using (var k = root.CreateSubKey(@"Software\Classes\Applications\Killendar.exe\shell\open\command"))
                    k.SetValue("", "\"" + exe + "\" \"%1\"");
                using (var k = root.CreateSubKey(@"Software\Classes\Applications\Killendar.exe\SupportedTypes"))
                {
                    k.SetValue(EventStore.Extension, "");
                    k.SetValue(".ics", "");
                }

                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            }
            catch { /* best-effort */ }
        }

        /// <summary>A machine-wide install's registration. HKCU Classes win over HKLM, so a per-user
        /// registration a portable launch wrote would keep sending double-clicks to that copy; it is
        /// cleared, leaving any other app's settings alone.</summary>
        internal static void RegisterMachine(RegistryKey machineRoot, RegistryKey userRoot, string exe, string? iconFolder = null)
        {
            Register(machineRoot, exe, iconFolder);
            ClearUserShadow(userRoot);
        }

        /// <summary>Removes Killendar's per-user registration when there is one. The machine copy
        /// calls this at startup, so the account that runs it loses a shadow even when another
        /// account answered the install's elevation prompt.</summary>
        internal static void ClearUserShadow(RegistryKey userRoot)
        {
            try
            {
                using var progId = userRoot.OpenSubKey(@"Software\Classes\" + ProgId);
                using var icsProgId = userRoot.OpenSubKey(@"Software\Classes\" + IcsProgId);
                using var application = userRoot.OpenSubKey(@"Software\Classes\Applications\Killendar.exe");
                if (progId == null && icsProgId == null && application == null) return;
            }
            catch { return; }
            Unregister(userRoot);
        }

        /// <summary>Takes it back out, from both uninstall paths. A ProgID pointing at a deleted exe
        /// is how you get a broken Open With list that nothing in the UI will offer to clean up.
        /// </summary>
        internal static void Unregister() => Unregister(Registry.CurrentUser);

        internal static void Unregister(RegistryKey root)
        {
            try
            {
                root.DeleteSubKeyTree(
                    @"Software\Classes\" + ProgId, throwOnMissingSubKey: false);
                root.DeleteSubKeyTree(
                    @"Software\Classes\" + IcsProgId, throwOnMissingSubKey: false);
                root.DeleteSubKeyTree(
                    @"Software\Classes\Applications\Killendar.exe", throwOnMissingSubKey: false);
                using (var k = root.OpenSubKey(
                           @"Software\Classes\.ics\OpenWithProgids", writable: true))
                    k?.DeleteValue(IcsProgId, throwOnMissingValue: false);
                bool removeExtension = false;
                using (var k = root.OpenSubKey(
                           @"Software\Classes\" + EventStore.Extension, writable: true))
                {
                    // Only drop the default if it is still ours - another app may have taken it.
                    if (k != null && (k.GetValue("") as string) == ProgId)
                        k.SetValue("", "");
                    removeExtension = k != null && IsEmptyExtensionKey(k);
                }
                // Leave nothing behind when the blanked key holds nothing else.
                if (removeExtension)
                    root.DeleteSubKey(@"Software\Classes\" + EventStore.Extension, throwOnMissingSubKey: false);
                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            }
            catch { /* best-effort */ }
        }

        /// <summary>True when the key has no subkeys and no values beyond an empty default.</summary>
        private static bool IsEmptyExtensionKey(RegistryKey key)
        {
            if (key.SubKeyCount > 0) return false;
            foreach (string name in key.GetValueNames())
                if (name.Length > 0 || !string.IsNullOrEmpty(key.GetValue("") as string)) return false;
            return true;
        }

        /// <summary>The calendar file handed to us on the command line, or null. Anything else is
        /// ignored, so a stray argument can never be mistaken for a calendar.</summary>
        internal static string? CalendarPathFrom(string[] args)
        {
            if (args.Length == 0) return null;
            string path = args[0];
            if (!File.Exists(path)) return null;
            string extension = Path.GetExtension(path);
            if (!string.Equals(extension, EventStore.Extension, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(extension, ".ics", StringComparison.OrdinalIgnoreCase)) return null;
            return Path.GetFullPath(path);
        }
    }
}

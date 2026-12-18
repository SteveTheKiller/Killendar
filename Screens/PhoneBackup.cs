using System.Globalization;
using System.Text.RegularExpressions;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>A folder outside the app that backups go into. On a phone it is the one somebody picked,
    /// which Android lets the app keep writing to; the app's own storage goes when the app is uninstalled.</summary>
    internal interface IBackupFolder
    {
        Task<IReadOnlyList<string>> Names();
        Task<Stream> Create(string name);
        Task<Stream> Open(string name);
        Task Delete(string name);
    }

    /// <summary>Backups of the calendar in use into a picked folder. Each is the engine's own verified backup,
    /// under the calendar's own key and the same name its Backups folder uses.</summary>
    internal static class PhoneBackup
    {
        internal const string FolderSetting = "PhoneBackupFolder";      // the folder, as the system lets the app find it again
        internal const string FolderNameSetting = "PhoneBackupFolderName";
        internal const string DaysSetting = "PhoneBackupEveryDays";      // 0 = only by hand
        internal const string KeepSetting = "PhoneBackupKeep";
        internal const string FailureSetting = "PhoneBackupFailure";
        internal const int DefaultDays = 1;
        internal const int DefaultKeep = 5;
        internal static readonly int[] DayChoices = [1, 7, 0];
        internal static readonly int[] KeepChoices = [3, 5, 7];
        private const string Stamp = "yyyy-MM-dd HHmmss";

        internal static string LastSetting(string calendarFile) => "PhoneBackupLast|" + calendarFile;

        internal static int Keep(string? setting) =>
            int.TryParse(setting, NumberStyles.Integer, CultureInfo.InvariantCulture, out int keep) && KeepChoices.Contains(keep) ? keep : DefaultKeep;

        internal static int Days(string? setting) =>
            int.TryParse(setting, NumberStyles.Integer, CultureInfo.InvariantCulture, out int days) && DayChoices.Contains(days) ? days : DefaultDays;

        internal static bool IsDue(DateTime? last, int days, DateTime now) =>
            days > 0 && (last == null || now - last.Value >= TimeSpan.FromDays(days));

        internal static string FileName(string calendarFile, DateTime when) =>
            Path.GetFileNameWithoutExtension(calendarFile) + " " + when.ToString(Stamp, CultureInfo.InvariantCulture) + EventStore.Extension;

        private static Regex Suffix { get; } = new(@" \d{4}-\d{2}-\d{2} \d{6}$", RegexOptions.CultureInvariant);

        /// <summary>The backups of one calendar among the names in a folder, newest first.</summary>
        internal static List<string> Of(IEnumerable<string> names, string calendarFile)
        {
            string stem = Path.GetFileNameWithoutExtension(calendarFile);
            return [.. names.Where(n => n.EndsWith(EventStore.Extension, StringComparison.OrdinalIgnoreCase)
                        && Path.GetFileNameWithoutExtension(n) is { } s && Suffix.Match(s) is { Success: true } m
                        && string.Equals(s[..m.Index], stem, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(n => n, StringComparer.Ordinal)];
        }

        /// <summary>Takes a verified backup of the open calendar and copies it into the folder, then deletes
        /// all but the newest `keep` of its backups there. Returns the name written.</summary>
        internal static Task<string> Run(IBackupFolder folder, EventStore store, DateTime now, int keep) =>
            Copy(folder, Take(store, now), EventStore.ActiveFile, keep);

        /// <summary>The engine's verified backup of the open calendar, in its own Backups folder. Taken at once,
        /// so a lock that closes the calendar right after does not stop it.</summary>
        internal static string Take(EventStore store, DateTime now) =>
            store.BackupNow(now) ?? throw new IOException(store.LastBackupError ?? "The backup could not be made.");

        /// <summary>Copies a backup Take wrote into the folder and prunes the calendar's backups there.</summary>
        internal static async Task<string> Copy(IBackupFolder folder, string written, string calendar, int keep)
        {
            string name = Path.GetFileName(written);
            var names = await folder.Names();
            // Same second: the backup already here stays. Deleting it first would leave none if the copy then
            // failed, and the newer one is kept in the engine's own Backups folder all the same.
            if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                try
                {
                    await using var to = await folder.Create(name);
                    await using var from = new FileStream(written, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    await from.CopyToAsync(to);
                }
                catch
                {
                    try { await folder.Delete(name); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FileNotFoundException) { }
                    throw;
                }
            foreach (string old in Of([.. names, name], calendar).Distinct(StringComparer.OrdinalIgnoreCase).Skip(Math.Max(1, keep)))
            {
                try { await folder.Delete(old); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FileNotFoundException) { }   // the next backup tries again
            }
            return name;
        }

        /// <summary>Brings a backup back as a calendar of its own, beside the others. The one in use is never
        /// replaced. Throws InvalidDataException for a file that is no calendar.</summary>
        internal static async Task<string> Restore(IBackupFolder folder, string name, string cacheFolder)
        {
            string stem = Path.GetFileNameWithoutExtension(name);
            if (Suffix.Match(stem) is { Success: true } m) stem = stem[..m.Index];
            await using var from = await folder.Open(name);
            return await Calendars.Import(from, stem + EventStore.Extension, cacheFolder);
        }
    }
}

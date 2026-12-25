using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Killendar.Models;

namespace Killendar.Services
{
    public partial class EventStore
    {
        // ============================================================
        // The Killendar files themselves. Manage Killendars drives all of this with the store
        // CLOSED, so every file - the active one included - is safe to rename, move or delete.
        // ============================================================

        /// <summary>Every .kcal in the data folder, name only, alphabetical.</summary>
        public static List<string> ListKillendars()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                return Directory.GetFiles(DataDir, "*" + Extension)
                                .Select(Path.GetFileName)
                                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                                .ToList()!;
            }
            catch { return []; }
        }

        /// <summary>Points the app at a different Killendar. Accepts a bare name inside DataDir or
        /// an absolute path anywhere.</summary>
        public static void SetActive(string nameOrPath) => Settings.Set("ActiveKillendar", nameOrPath);

        /// <summary>Creates an empty Killendar in the data folder and returns its file name. A
        /// zero-byte file is a valid empty SQLite database; the schema lands on first open, which
        /// keeps this cheap and means a create can never half-succeed.</summary>
        public static string CreateKillendar(string? baseName = null)
        {
            Directory.CreateDirectory(DataDir);
            string stem = string.IsNullOrWhiteSpace(baseName) ? "Killendar-new" : baseName!.Trim();
            string name = stem + Extension;
            for (int i = 2; File.Exists(Path.Combine(DataDir, name)); i++)
                name = stem + "-" + i + Extension;
            File.Create(Path.Combine(DataDir, name)).Dispose();
            return name;
        }

        /// <summary>The same for one that another device offers. It gets the name that it has there, as far as a file can have it.</summary>
        internal static string CreateOffered(string title) => CreateKillendar(FileNames.Clean(title) is { Length: > 0 } name ? name : "Killendar");

        /// <summary>Renames a Killendar inside the data folder. Retargets the active setting when
        /// the active file is the one renamed - without that the app would quietly create a fresh
        /// empty Killendar at the old name on the next open.</summary>
        /// <summary>The most recent rename, so a caller holding the old name (Manage Killendars'
        /// return path) can follow it instead of reopening, and so recreating, the old file.</summary>
        internal static (string From, string To)? LastRename
        {
            get => _renames.Count == 0 ? null : _renames[_renames.Count - 1];
            set { if (value is { } rename) _renames.Add(rename); else _renames.Clear(); }
        }

        /// <summary>Every rename since the list was last cleared, oldest first. Renaming A to B to
        /// C in one Manage session must still lead from A to C.</summary>
        private static readonly System.Collections.Generic.List<(string From, string To)> _renames = [];

        /// <summary>The name <paramref name="name"/> has now, following every rename made since the
        /// list was cleared. A name that was never renamed comes back unchanged.</summary>
        internal static string FollowRenames(string name)
        {
            foreach (var (from, to) in _renames.ToArray())
                if (FileNames.Same(name, from)) name = to;
            return name;
        }

        public static void RenameKillendar(string oldName, string newName)
        {
            SqliteConnection.ClearAllPools();
            string oldPath = Path.Combine(DataDir, oldName), newPath = Path.Combine(DataDir, newName);
            File.Move(oldPath, newPath);
            // The active setting is retargeted before anything else follows the rename. If it
            // cannot be saved (a sync client or antivirus holding settings.json), the rename is
            // undone: the next launch reads the old name from disk and must find the file there.
            if (FileNames.Same(oldName, ActiveFile) &&!RetargetActive(newName))
            {
                File.Move(newPath, oldPath);
                throw new SettingsWriteException(UiText.Loc("Str_Settings_RenameUndone"));
            }
            RenameBackups(oldPath, newPath);
            LastRename = (oldName, newName);
            ShownCalendars.Renamed(oldName, newName);
        }

        /// <summary>Points the active setting at <paramref name="name"/>, retrying briefly because
        /// the usual cause of a failed write is a short-lived lock on settings.json.</summary>
        private static bool RetargetActive(string name)
        {
            for (int attempt = 1; ; attempt++)
            {
                if (Settings.TrySet("ActiveKillendar", name)) return true;
                if (attempt >= 3) return false;
                System.Threading.Thread.Sleep(100 * attempt);
            }
        }

        /// <summary>Deletes <paramref name="name"/> and, when it was the active Killendar, points the
        /// setting at one that exists so the next launch does not recreate the deleted name empty.
        /// A delete cannot be undone, so a setting that cannot be saved is reported instead.</summary>
        public static void DeleteKillendarAndRetarget(string name)
        {
            DeleteKillendar(name);
            if (!FileNames.Same(name, ActiveFile)) return;
            var left = ListKillendars();
            if (!RetargetActive(left.Count > 0 ? left[0] : DefaultFileName))
                throw new SettingsWriteException(UiText.Loc("Str_Settings_DeleteNotSaved"));
        }

        public static void DeleteKillendar(string name)
        {
            SqliteConnection.ClearAllPools();
            File.Delete(Path.Combine(DataDir, name));
            DeleteBackups(Path.Combine(DataDir, name));
            ShownCalendars.Forget(name);
        }

        /// <summary>Uses an existing .kcal in the data folder or copies an external one into it.
        /// External files are copied because a live Killendar must not write into a Downloads folder
        /// or network share.</summary>
        public static string ImportKillendar(string sourcePath)
            => ImportKillendarInto(sourcePath, DataDir);

        internal static bool IsInDataDir(string path) =>
            SameDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!, DataDir);

        internal static string ImportKillendarInto(string sourcePath, string dataDir)
        {
            Directory.CreateDirectory(dataDir);
            string source = Path.GetFullPath(sourcePath);
            if (!File.Exists(source)) throw new FileNotFoundException("Killendar file not found.", source);
            if (SameDirectory(Path.GetDirectoryName(source)!, dataDir))
                return Path.GetFileName(source);

            string stem = Path.GetFileNameWithoutExtension(source);
            if (string.IsNullOrWhiteSpace(stem)) stem = "Imported";
            string name = stem + Extension;
            for (int i = 2; File.Exists(Path.Combine(dataDir, name)); i++)
                name = stem + "-" + i + Extension;
            File.Copy(source, Path.Combine(dataDir, name));
            return name;
        }

        private static bool SameDirectory(string left, string right) =>
            string.Equals(Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                          Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                          FileNames.Comparison);
    }
}

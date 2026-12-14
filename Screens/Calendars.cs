using System.Text;
using Killendar.Services;
using Microsoft.Data.Sqlite;

namespace Killendar.Screens
{
    /// <summary>The .kcal files on this phone, beyond what the engine does with them itself.</summary>
    internal static class Calendars
    {
        private const string Plain = "SQLite format 3\0";

        internal static string PathOf(string file) => Path.Combine(EventStore.DataDir, file);

        internal static bool IsActive(string file) => FileNames.Same(file, EventStore.ActiveFile);

        // The same on every system, so that a file can go back to Windows under its name.
        internal static string Clean(string name) =>
            new string([.. name.Where(c => c >= ' ' && !"\\/:*?\"<>|".Contains(c))]).Trim().TrimEnd('.');

        /// <summary>Copies a picked file in as a Killendar of its own and returns its name. Throws
        /// InvalidDataException for a file that is none.</summary>
        internal static async Task<string> Import(Stream source, string name, string cacheFolder)
        {
            string folder = Directory.CreateDirectory(Path.Combine(cacheFolder, "incoming-" + Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string stem = Clean(Path.GetFileNameWithoutExtension(name));
                string incoming = Path.Combine(folder, (stem.Length == 0 ? "Imported" : stem) + EventStore.Extension);
                using (var to = File.Create(incoming)) await source.CopyToAsync(to);
                Check(incoming);
                return EventStore.ImportKillendar(incoming);
            }
            finally { Directory.Delete(folder, true); }
        }

        private static void Check(string path)
        {
            using (var file = File.OpenRead(path))
            {
                byte[] start = new byte[16];
                int read = file.ReadAtLeast(start, 16, throwOnEndOfStream: false);
                if (read < 16) throw new InvalidDataException(Path.GetFileName(path));
                if (Encoding.ASCII.GetString(start) != Plain)
                {
                    // An encrypted one looks like noise. Its size is still one of whole pages, which tells
                    // it from nearly anything else somebody might pick by mistake.
                    if (file.Length % 4096 == 0) return;
                    throw new InvalidDataException(Path.GetFileName(path));
                }
            }
            try
            {
                using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ConnectionString);
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name = 'events'";
                if ((long)command.ExecuteScalar()! == 0) throw new InvalidDataException("no events");
            }
            catch (SqliteException ex) { throw new InvalidDataException(ex.Message, ex); }
        }

        /// <summary>Whether a password is the one of a file. The file itself stays as it is, open or not.</summary>
        internal static bool Opens(string file, string password)
        {
            if (password.Length == 0) return false;
            try
            {
                using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = PathOf(file), Mode = SqliteOpenMode.ReadOnly, Password = password, Pooling = false }.ConnectionString);
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "SELECT count(*) FROM sqlite_master";   // only reading checks the key
                command.ExecuteScalar();
                return true;
            }
            catch (SqliteException) { return false; }
        }
    }
}

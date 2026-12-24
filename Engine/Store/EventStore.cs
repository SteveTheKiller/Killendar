using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Killendar.Models;

namespace Killendar.Services
{
    /// <summary>
    /// Every appointment in the open Killendar. The durable store is a SQLite database - one
    /// .kcal file is one Killendar - optionally encrypted at rest with SQLCipher (see
    /// SqlCipherBootstrap). Reads are served from an in-memory mirror rather than SQL, because
    /// every view repaint calls GetInRange or GetOnDay and a heavy calendar is a few thousand
    /// events: cheap to hold, and it keeps the query semantics the views already depend on
    /// identical to the JSON implementation this replaces.
    ///
    /// Changed fires after any mutation so the views can repaint without polling.
    ///
    /// TIME HANDLING, the one thing to get right: in memory Start and End are LOCAL, because the
    /// views format them directly. On disk they are UTC. All-day events are the exception - they
    /// are floating calendar dates and are stored unconverted, or an all-day appointment slides
    /// to the previous day for everyone east of UTC.
    /// </summary>
    public partial class EventStore
    {
        // The provider installs exactly once per process, before the first open, and the native
        // has to be on the loader path before that. raw.SetProvider, NOT Batteries_V2.Init():
        // the bundle's dynamic loader probes Assembly.Location, which is empty under Costura,
        // and crashes at startup.
        static EventStore()
        {
            SqlCipherBootstrap.EnsureLoaded();
            SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlcipher());
            // SQLCipher writes every failed decryption (a wrong password, a file that is not a
            // calendar) to the console as "ERROR CORE". Killendar reports those itself, so the
            // log is off for the whole process: the command line and test runs stay clean.
            using var quiet = new SqliteConnection("Data Source=:memory:");
            quiet.Open();
            using var command = quiet.CreateCommand();
            command.CommandText = "PRAGMA cipher_log_level = NONE";
            command.ExecuteNonQuery();
        }

        public const string Extension = ".kcal";
        public const string DefaultFileName = "Default" + Extension;
        // 2: categories (events.categories assignment string + the categories definition table).
        // 3: repeats (repeat_* columns, skip_dates, and series_id / occurrence_start for the
        //    rows that replace a single date of a series).
        // 4: recurrence source time basis, wall-clock anchor, and source zone.
        // 5: recurrence week boundary, with Sunday preserving native series.
        // 6: precise recurrence exclusions, end limits, and original occurrence identities.
        // 7: nominal calendar days and elapsed subday duration components.
        // 8: the imported UID and the meeting details carried through, kept verbatim for export;
        //    the `deleted` table behind Recently deleted.
        private const int SchemaVersion = 12;

        /// <summary>Default per-user folder. Manage Killendars can override it, including with
        /// the executable folder for a self-contained portable copy.</summary>
        public static string DefaultDataDir => Path.Combine(AppPaths.RoamingData, "Killendar");

        public static string DataDir => Settings.Get("KillendarDataDir") is string configured &&
                                        !string.IsNullOrWhiteSpace(configured)
            ? Path.GetFullPath(configured)
            : DefaultDataDir;

        public static void SetDataDir(string path)
        {
            path = Path.GetFullPath(path);
            Directory.CreateDirectory(path);
            // Fail before persisting an unusable location (notably Program Files when an installed
            // copy offers portable mode without elevation).
            string probe = Path.Combine(path, ".killendar-write-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (File.Create(probe)) { }
            File.Delete(probe);
            // Both values or neither: a folder saved without its active name would open an empty
            // calendar under the old name in the new folder on the next launch.
            string previous = Settings.Get("KillendarDataDir") ?? "";
            if (!Settings.TrySet("KillendarDataDir", path))
                throw new SettingsWriteException(UiText.Loc("Str_Settings_NotSaved"));
            if (!Settings.TrySet("ActiveKillendar", DefaultFileName))
            {
                Settings.TrySet("KillendarDataDir", previous);
                throw new SettingsWriteException(UiText.Loc("Str_Settings_NotSaved"));
            }
        }

        /// <summary>File name of the active Killendar inside DataDir, or an absolute path when the
        /// user opened one from elsewhere. Manage Killendars switches this.</summary>
        public static string ActiveFile =>
            Settings.Get("ActiveKillendar") is string s && !string.IsNullOrWhiteSpace(s)
                ? s : DefaultFileName;

        public static string ActivePath =>
            Path.IsPathRooted(ActiveFile) ? ActiveFile : Path.Combine(DataDir, ActiveFile);

        private SqliteConnection? _db;
        private string? _password;          // key of the open db (null = plaintext)
        private string _file = "";
        private List<CalendarEvent> _events = [];

        /// <summary>Raised after any add, update, delete or import.</summary>
        public event Action? Changed;

        /// <summary>A calendar can be used from now on, also the same one again after a new password.
        /// Not for one that's only read.</summary>
        internal event Action? Opened;

        /// <summary>The open calendar isn't open anymore. True if it needs a password to open again.</summary>
        internal event Action<bool>? Closed;

        public IReadOnlyList<CalendarEvent> Events => _events;

        /// <summary>Set when the last open or load failed; the UI surfaces it in the status bar.</summary>
        public string? LoadError { get; private set; }

        /// <summary>Set when the last open failed because the file needs a password. The unlock
        /// screen keys off this rather than parsing LoadError.</summary>
        public bool NeedsPassword { get; private set; }

        /// <summary>Count migrated out of events.json on this launch, for the status bar. 0 = none.</summary>
        public int MigratedCount { get; private set; }

        /// <summary>Why a pre-database events.json was left where it is, or null. Unlike
        /// LoadError this never stops a calendar from opening.</summary>
        public string? MigrationWarning { get; private set; }

        public bool IsOpen => _db != null;
        public bool HasPassword => _password != null;
        public string FilePath => _file;

        /// <summary>Name of the open Killendar without the extension, for the title bar.</summary>
        public string DisplayName =>
            string.IsNullOrEmpty(_file) ? "" : Path.GetFileNameWithoutExtension(_file);

        /// <summary>Constructs an unopened store. Opening is driven by Security.cs, which has to
        /// decide between a silent open and an unlock prompt first.</summary>
        public EventStore() { }

        // ============================================================
        // Open / close
        // ============================================================

        /// <summary>Creates the data folder and migrates a pre-database events.json if that is all
        /// there is. Call once before the first Open, so the encryption probe has a file to look
        /// at. Never throws; a migration problem lands in LoadError.</summary>
        public void Prepare()
        {
            LoadError = null;
            NeedsPassword = false;
            try
            {
                Directory.CreateDirectory(DataDir);
                MigrateFromJsonIfNeeded();
            }
            catch (Exception ex) { LoadError = ex.Message; }
        }

        /// <summary>Prepare then open the active Killendar without prompting. Never throws: a key
        /// failure sets NeedsPassword, anything else sets LoadError, and the calendar comes up
        /// empty either way. Security.cs uses the prompting path instead; this exists for callers
        /// that just want a best-effort open.</summary>
        public void OpenActive(string? password = null)
        {
            Prepare();
            if (LoadError != null) return;
            try { Open(ActivePath, password); }
            catch (SqliteException ex) when (IsKeyFailure(ex))
            {
                NeedsPassword = true;
                _events = [];
            }
            catch (Exception ex)
            {
                LoadError = ex.Message;
                _events = [];
            }
        }

        /// <summary>Opens (creating if needed) a Killendar. Throws SqliteException on a wrong
        /// password. The key rides in the connection string, never as a PRAGMA after Open - see
        /// the remarks on Cs().</summary>
        public void Open(string path, string? password = null)
        {
            Close();
            _events = [];
            LoadError = null;
            NeedsPassword = false;
            SqliteConnection? db = null;
            try
            {
                var dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                db = new SqliteConnection(Cs(path, password));
                db.Open();
                // Force the key check right here. Open() on its own validates nothing, and a lazy
                // failure surfaces later as a corrupt-looking calendar instead of a prompt.
                using var probe = db.CreateCommand();
                probe.CommandText = "SELECT count(*) FROM sqlite_master";
                probe.ExecuteScalar();
                RefuseUntrustedSchema(db);

                // Initialize privately so a schema or decoding failure cannot expose a usable
                // looking connection or appointments from the previous calendar.
                var candidate = new EventStore { _db = db };
                candidate.EnsureSchema();
                candidate.RepairUnreadableIds();
                candidate.SaveClocks(candidate.LoadIntoMemory());
                CategoryDefinitions.Refresh(candidate);
                _db = db;
                _events = candidate._events;
                _readIn = candidate._readIn;
                _fileVersion = candidate._fileVersion;
                _unread = false;
                _password = string.IsNullOrEmpty(password) ? null : password;
                _file = path;
            }
            catch (Exception ex)
            {
                db?.Dispose();
                _db = null;
                _events = [];
                LoadError = ex.Message;
                NeedsPassword = ex is SqliteException sqlite && IsKeyFailure(sqlite);
                CategoryDefinitions.Refresh(this);
                SqliteConnection.ClearAllPools();
                throw;
            }
            Opened?.Invoke();
        }

        /// <summary>Loads an existing calendar for scriptable queries without creating files,
        /// migrating data, or changing its schema. An encrypted file needs its password.</summary>
        public void OpenReadOnly(string path, string? password = null)
        {
            Close();
            if (!Path.IsPathRooted(path) || !File.Exists(path))
                throw new FileNotFoundException("The Killendar file was not found");
            var builder = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false,
            };
            if (!string.IsNullOrEmpty(password)) builder.Password = password;
            var db = new SqliteConnection(builder.ConnectionString);
            try
            {
                db.Open();
                using (var probe = db.CreateCommand())
                {
                    probe.CommandText = "PRAGMA query_only = ON; SELECT count(*) FROM sqlite_master";
                    probe.ExecuteScalar();
                }
                RefuseUntrustedSchema(db);
                _db = db;
                _file = path;
                LoadIntoMemory();
            }
            catch
            {
                db.Dispose();
                _db = null;
                _file = "";
                _events = [];
                SqliteConnection.ClearAllPools();
                throw;
            }
        }

        /// <summary>
        /// A .kcal can come from anyone, so its schema is treated as data, not as code to run.
        /// Functions with side effects are kept out of schema objects, oversized cells are
        /// caught, a damaged file is refused, and a file carrying triggers or views is refused
        /// before the app writes anything that could fire them. Killendar never creates either.
        /// </summary>
        private static void RefuseUntrustedSchema(SqliteConnection db)
        {
            using (var pragmas = db.CreateCommand())
            {
                pragmas.CommandText = "PRAGMA trusted_schema = OFF; PRAGMA cell_size_check = ON;";
                pragmas.ExecuteNonQuery();
            }
            using (var objects = db.CreateCommand())
            {
                objects.CommandText = "SELECT type, name FROM sqlite_master WHERE type IN ('trigger', 'view') LIMIT 1";
                using var reader = objects.ExecuteReader();
                if (reader.Read())
                    throw new InvalidDataException("This Killendar file contains a " + reader.GetString(0) +
                        " (" + reader.GetString(1) + ") that Killendar never creates, so it was not opened.");
            }
            using var check = db.CreateCommand();
            check.CommandText = "PRAGMA quick_check(1)";
            if (check.ExecuteScalar() is not string result || result != "ok")
                throw new InvalidDataException("This Killendar file is damaged and was not opened.");
        }

        /// <summary>
        /// Lets go of the file and keeps the appointments already read. For a calendar that is
        /// only shown (ShownCalendars): every query is answered from memory, and a held file
        /// could not be renamed or deleted from Manage Killendars while it is shown.
        /// </summary>
        internal void ReleaseFile()
        {
            _db?.Dispose();
            _db = null;
        }

        public void Close()
        {
            WaitForBackgroundBackup();
            bool wasOpen = _db != null, locked = _password != null;
            _db?.Dispose();
            _db = null;
            _password = null;
            _file = "";
            _events = [];   // a closed (or locked) calendar keeps nothing readable in memory
            _unpublished = false;
            ForgetHistory();
            // Dispose does NOT release the file handle - the pool keeps it. Anything that swaps
            // the file underneath (password change, switching Killendars) needs this.
            SqliteConnection.ClearAllPools();
            if (wasOpen) Closed?.Invoke(locked);
        }

        /// <summary>
        /// Builds a connection string with the key embedded. Load-bearing, and NOT
        /// interchangeable with "PRAGMA key" after Open(): Microsoft.Data.Sqlite pools
        /// connections keyed on the whole connection string, so a pooled connection comes back
        /// already keyed and silently ignores a later PRAGMA - meaning A WRONG PASSWORD READS
        /// THE DATABASE. With the key in the connection string a wrong password gets its own
        /// pool entry and fails with SQLite error 26.
        /// </summary>
        private static string Cs(string path, string? password)
        {
            var b = new SqliteConnectionStringBuilder { DataSource = path };
            if (!string.IsNullOrEmpty(password)) b.Password = password;
            return b.ConnectionString;
        }

        /// <summary>SQLCipher reports a bad key as "file is not a database" (26), the same code a
        /// genuinely corrupt file gives. Treating both as "needs a password" is the safe way
        /// round: the unlock screen offers a New Killendar escape hatch either way, and we never
        /// silently start empty over a file that only needed a key.</summary>
        internal static bool IsKeyFailure(SqliteException ex) =>
            ex.SqliteErrorCode == 26 || ex.SqliteExtendedErrorCode == 26;

        /// <summary>True when a .kcal exists and cannot be read without a key. Manage Killendars
        /// uses this for its encrypted flags. Only a key failure counts: a plaintext file that
        /// another program holds open or locks is not encrypted, and opening it reports why it
        /// could not be read instead of asking for a password it never had.</summary>
        public static bool IsEncryptedFile(string path)
        {
            if (!File.Exists(path)) return false;
            try
            {
                // The builder quotes the path: a file name may hold a ';'.
                using var probe = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly }.ConnectionString);
                probe.Open();
                using var cmd = probe.CreateCommand();
                cmd.CommandText = "SELECT count(*) FROM sqlite_master";
                cmd.ExecuteScalar();
                return false;
            }
            catch (SqliteException ex) { return IsKeyFailure(ex); }
            finally { SqliteConnection.ClearAllPools(); }
        }

        public static bool ActiveIsEncrypted() => IsEncryptedFile(ActivePath);
    }
}

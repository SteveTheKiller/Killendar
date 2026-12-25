using System.Text.Json;
using System.Text.Json.Serialization;
using Killendar.Services;
using KillerFamily.Sync;

namespace Killendar.Screens
{
    /// <summary>A Killendar that has to go from this phone, and what somebody reads about it afterwards.</summary>
    /// <param name="By">The device that did it, if anybody knows.</param>
    /// <param name="IsGone">Nothing is left but to say so.</param>
    /// <param name="IsKept">It doesn't go (<see cref="Erasing.Begin"/>), and there is only to say that it isn't in sync anymore.</param>
    /// <param name="Device">Whose keys go with it, as long as it isn't gone.</param>
    internal sealed record RemovedKillendar(string File, string Title, string? By, DateTime On, bool IsGone = false, bool IsKept = false, string? Device = null)
    {
        internal bool Waits => !IsGone && !IsKept;
    }

    [JsonSerializable(typeof(RemovedKillendar[]))]
    internal sealed partial class RemovedTypes : JsonSerializerContext;

    /// <summary>
    /// Another device has taken this phone out of sync, because it's lost or because somebody else has it now. As soon as the phone
    /// hears of that, the Killendar goes, with everything the app has kept from it. A computer never does this. What counts is the
    /// step that the other device has signed, and never what a server says.
    /// It's written down before anything goes, because the phone can end the app in the middle of it.
    /// </summary>
    internal static class Erasing
    {
        private static readonly Lock Gate = new();
        private static string FilePath => Path.Combine(Path.GetDirectoryName(Settings.FilePath)!, "removed.json");

        /// <summary>One for each Killendar, until somebody has read what became of it.</summary>
        internal static RemovedKillendar[] All
        {
            get
            {
                lock (Gate)
                {
                    try { return File.Exists(FilePath) ? JsonSerializer.Deserialize(File.ReadAllText(FilePath), RemovedTypes.Default.RemovedKillendarArray) ?? [] : []; }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return []; }
                }
            }
        }

        private static void Write(RemovedKillendar[] all)
        {
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(all, RemovedTypes.Default.RemovedKillendarArray));
            File.Move(FilePath + ".tmp", FilePath, overwrite: true);
        }

        internal static bool IsDue(SyncHost host) => host.Loop is { Removed: true, Status.RemovedOn: not null };

        /// <summary>
        /// While the Killendar is still open. After this it goes, whatever happens. Only if nobody had said yet that what's in it
        /// joins the other devices, it stays: that was never sent, so it's nowhere else. Then sync is turned off here, which takes
        /// away whatever came from the others, and nobody had seen that yet.
        /// </summary>
        internal static async Task<Fate> Begin(EventStore store, SyncHost sync, Host host)
        {
            if (sync.Loop is not { Status: { RemovedOn: { } on } status } loop) return Fate.NotYet;
            bool isKept = status.NeverJoined;
            var one = new RemovedKillendar(EventStore.ActiveFile, store.DisplayName, status.RemovedBy, on, IsKept: isKept, Device: isKept ? null : loop.Device);
            lock (Gate) Write([.. All.Where(o => o.IsGone || o.File != one.File), one]);
            bool isOff = false;
            try
            {
                isOff = await loop.TurnOff(CancellationToken.None);   // this device's keys, which aren't in the file
                if (!isOff) host.Log(new InvalidOperationException("The Killendar was closed before sync could be turned off."));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { host.Log(ex); }
            return !isKept ? Fate.Goes : isOff ? Fate.Stays : Fate.NotYet;
        }

        internal enum Fate
        {
            /// <summary>As soon as nothing has it open anymore (<see cref="Finish"/>).</summary>
            Goes,
            /// <summary>It doesn't sync anymore, and <see cref="Clean"/> comes next.</summary>
            Stays,
            /// <summary>It would stay, and sync is still on. The next check or start tries again.</summary>
            NotYet,
        }

        /// <summary>What came from the others was deleted, and a file keeps that until something else needs the room. This one is on a
        /// phone that may be lost. Only while nothing else uses the store.</summary>
        internal static void Clean(EventStore store, Host host)
        {
            try { store.Rebuild(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { host.Log(ex); }
        }

        /// <summary>Once nothing has it open anymore, and before anything is opened again. If the phone ends the app in here, the
        /// next start does all of it once more, so the file itself goes last: as long as it's there, no new one can have its name.
        /// Until then the phone goes on waking the app.</summary>
        internal static void Finish(Host host)
        {
            lock (Gate)
            {
                foreach (var one in All.Where(o => o.Waits))
                {
                    ReminderBook.Clear();
                    host.Fingerprint?.Forget(one.File);
                    WhileLocked.Forget(host, one.File);
                    try { if (one.Device != null) host.SyncMeans?.Forget(one.Device); }
                    catch (SyncSecretsException ex) { host.Log(ex); }   // the Killendar goes all the same
                    if (Directory.Exists(Transfer.SharedFolder(host))) Directory.Delete(Transfer.SharedFolder(host), true);
                    // What an app that was ended in the middle of something may have left beside it.
                    foreach (string end in new[] { "-wal", "-shm", "-journal", ".bak", ".rekey", ".rekey-journal" }) File.Delete(Path.Combine(EventStore.DataDir, one.File) + end);
                    try { EventStore.DeleteKillendarAndRetarget(one.File); }
                    catch (SettingsWriteException ex) { host.Log(ex); }   // the file is gone all the same, and opening looks for another one
                    Write([.. All.Select(o => o == one ? one with { IsGone = true, Device = null } : o)]);
                    CheckBook.Set(one.File, false, DateTime.UtcNow);
                }
            }
        }

        /// <summary>What somebody has to read next.</summary>
        internal static RemovedKillendar? News => All.FirstOrDefault(o => !o.Waits);

        /// <summary>Somebody has read it.</summary>
        internal static void Forget(RemovedKillendar one)
        {
            lock (Gate)
            {
                if (All.Where(o => o != one).ToArray() is { Length: > 0 } others) Write(others);
                else File.Delete(FilePath);
            }
        }
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;
using Killendar.Services;
using KillerFamily.Sync;

namespace Killendar.Screens
{
    /// <summary>A Killendar that has to go from this phone, and what somebody reads about it afterwards.</summary>
    /// <param name="By">The device that did it, if anybody knows.</param>
    /// <param name="IsGone">Nothing is left but to say so.</param>
    internal sealed record RemovedKillendar(string File, string Title, string? By, DateTime On, bool IsGone = false);

    [JsonSerializable(typeof(RemovedKillendar))]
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

        internal static RemovedKillendar? Now
        {
            get
            {
                try { return File.Exists(FilePath) ? JsonSerializer.Deserialize(File.ReadAllText(FilePath), RemovedTypes.Default.RemovedKillendar) : null; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
            }
        }

        private static void Write(RemovedKillendar one)
        {
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(one, RemovedTypes.Default.RemovedKillendar));
            File.Move(FilePath + ".tmp", FilePath, overwrite: true);
        }

        internal static bool IsDue(SyncHost host) => host.Loop is { Removed: true, Status.RemovedOn: not null };

        /// <summary>While the Killendar is still open. After this it goes, whatever happens.</summary>
        internal static async Task Begin(EventStore store, SyncHost sync, Host host)
        {
            if (sync.Loop is not { Status: { RemovedOn: { } on } status } loop) return;
            Write(new(EventStore.ActiveFile, store.DisplayName, status.RemovedBy, on));
            try { await loop.TurnOff(CancellationToken.None); }   // this device's keys, which aren't in the file
            catch (Exception ex) when (ex is not OutOfMemoryException) { host.Log(ex); }
        }

        /// <summary>Once nothing has it open anymore, and before anything is opened again. If the phone ends the app in here, the
        /// next start does all of it once more, so the file itself goes last: as long as it's there, no new one can have its name.</summary>
        internal static void Finish(Host host)
        {
            lock (Gate)
            {
                if (Now is not { IsGone: false } one) return;
                ReminderBook.Clear();
                CheckBook.Set(one.File, false, DateTime.UtcNow);
                host.Fingerprint?.Forget(one.File);
                WhileLocked.Forget(host, one.File);
                if (Directory.Exists(Transfer.SharedFolder(host))) Directory.Delete(Transfer.SharedFolder(host), true);
                // What an app that was ended in the middle of something may have left beside it.
                foreach (string end in new[] { "-wal", "-shm", "-journal", ".bak", ".rekey" }) File.Delete(Path.Combine(EventStore.DataDir, one.File) + end);
                try { EventStore.DeleteKillendarAndRetarget(one.File); }
                catch (SettingsWriteException ex) { host.Log(ex); }   // the file is gone all the same, and opening looks for another one
                Write(one with { IsGone = true });
            }
        }

        /// <summary>Somebody has read it.</summary>
        internal static void Forget() => File.Delete(FilePath);
    }
}

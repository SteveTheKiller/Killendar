using System;
using System.IO;
using System.Linq;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    public sealed class LinuxFactAttribute : FactAttribute
    {
        public LinuxFactAttribute()
        {
            if (!OperatingSystem.IsLinux()) Skip = "Linux file names only.";
        }
    }

    // Linux tells Work.kcal from work.kcal, and allows the characters the engine's lists use as
    // separators because Windows forbids them.
    [Collection("Calendar settings")]
    public sealed class LinuxFileTests : IDisposable
    {
        private readonly string _root = Path.Combine(TestScratch.Root, "linux-names", Guid.NewGuid().ToString("N"));
        private readonly string? _savedDir = Settings.Get("KillendarDataDir");
        private readonly string? _savedActive = Settings.Get("ActiveKillendar");
        private readonly string? _savedShown = Settings.Get(ShownCalendars.Setting);

        public LinuxFileTests()
        {
            Directory.CreateDirectory(_root);
            EventStore.SetDataDir(_root);
            Settings.Set(ShownCalendars.Setting, "");
        }

        public void Dispose()
        {
            Settings.Set("KillendarDataDir", _savedDir ?? "");
            Settings.Set("ActiveKillendar", _savedActive ?? "");
            Settings.Set(ShownCalendars.Setting, _savedShown ?? "");
            Directory.Delete(_root, true);
        }

        [LinuxFact]
        public void DeletingACalendarLeavesTheOneWhoseNameDiffersOnlyInCase()
        {
            string kept = Path.Combine(_root, "Work.kcal");
            var store = new EventStore();
            store.Open(kept);
            string backup = store.BackupNow(new DateTime(2026, 12, 13, 9, 0, 0))!;
            store.Close();
            File.Copy(kept, Path.Combine(_root, "work.kcal"));
            EventStore.SetActive("Work.kcal");

            EventStore.DeleteKillendarAndRetarget("work.kcal");

            Assert.True(File.Exists(backup));
            Assert.Equal("Work.kcal", EventStore.ActiveFile);
            Assert.Equal("Work.kcal", Assert.Single(EventStore.ListKillendars()));
        }

        [LinuxFact]
        public void RenamingACalendarLeavesTheOneWhoseNameDiffersOnlyInCase()
        {
            File.WriteAllBytes(Path.Combine(_root, "Work.kcal"), []);
            File.WriteAllBytes(Path.Combine(_root, "work.kcal"), []);
            EventStore.SetActive("Work.kcal");
            try
            {
                EventStore.RenameKillendar("work.kcal", "Home.kcal");

                Assert.Equal("Work.kcal", EventStore.ActiveFile);
                Assert.Equal("Work.kcal", EventStore.FollowRenames("Work.kcal"));
            }
            finally { EventStore.LastRename = null; }
        }

        [LinuxFact]
        public void ShownCalendarsKeepNamesWindowsWouldNotAllow()
        {
            var entries = new[] { ("a*b|c.kcal", "#8E6CC9"), ("100%.kcal", "#D08A2E"), ("A*b|c.kcal", "#2E9C94") };
            Assert.Equal(entries, ShownCalendars.Parse(ShownCalendars.Format(entries)).ToArray());
        }

        [LinuxFact]
        public void AProfileFolderThatDoesNotExistYetStillHasAPath()
        {
            string? old = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            string missing = Path.Combine(_root, "not-made-yet");
            try
            {
                Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", missing);
                Assert.Equal(missing, AppPaths.Resolve(null, "Roaming", Environment.SpecialFolder.ApplicationData));
            }
            finally { Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", old); }
        }
    }
}

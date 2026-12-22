using System;
using System.Diagnostics;
using System.IO;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>Where a just-me uninstall's own copy of the app runs from.</summary>
    public sealed class UninstallFolderTests : IDisposable
    {
        private readonly string _local = Path.Combine(TestScratch.Root, "uninstall-folder-" + Guid.NewGuid().ToString("N"));
        private string Temp => Path.Combine(_local, "Temp");

        public UninstallFolderTests() => Directory.CreateDirectory(_local);

        [Fact]
        public void ItIsTemp()
        {
            Directory.CreateDirectory(Temp);
            Assert.Equal(Temp, App.UserUninstallStagingRoot(_local));
        }

        /// <summary>The uninstall refuses to run through a link, so a Temp moved to another drive needs another folder.</summary>
        [Fact]
        public void ItIsTheAppsOwnFolderWhenTempIsALink()
        {
            string elsewhere = Path.Combine(_local, "elsewhere");
            Directory.CreateDirectory(elsewhere);
            using (var link = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + Temp + "\" \"" + elsewhere + "\"")
                { UseShellExecute = false, CreateNoWindow = true })!)
                link.WaitForExit();
            Assert.True(File.GetAttributes(Temp).HasFlag(FileAttributes.ReparsePoint));

            Assert.Equal(Path.Combine(_local, "Killendar"), App.UserUninstallStagingRoot(_local));
        }

        public void Dispose()
        {
            // The link goes first and by itself, so nothing is ever deleted through it.
            if (Directory.Exists(Temp)) Directory.Delete(Temp);
            Directory.Delete(_local, recursive: true);
        }
    }
}

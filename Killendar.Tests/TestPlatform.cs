using System;
using System.IO;
using System.Runtime.InteropServices;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>A test that holds a file open to make a write, delete or rename fail. Linux lets
    /// all three through whoever has the file open, so there is nothing to test there.</summary>
    public sealed class WindowsLockFactAttribute : FactAttribute
    {
        public WindowsLockFactAttribute()
        {
            if (!TestPlatform.Windows) Skip = "Needs Windows file locks.";
        }
    }

    internal static class TestPlatform
    {
        internal static readonly bool Windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

        /// <summary>These tests are written against Pacific time, whichever name it goes by here.</summary>
        internal static void RequirePacificTime() =>
            Assert.Contains(TimeZoneInfo.Local.Id, new[] { "Pacific Standard Time", "America/Los_Angeles" });

        /// <summary>Makes <paramref name="path"/> impossible to replace until disposed: held open on
        /// Windows, in a read-only folder elsewhere.</summary>
        internal static IDisposable BlockReplacing(string path, FileShare share = FileShare.None)
        {
#if !NETFRAMEWORK
            if (!OperatingSystem.IsWindows()) return new ReadOnlyFolder(Path.GetDirectoryName(path)!);
#endif
            return new FileStream(path, FileMode.Open, FileAccess.Read, share);
        }

#if !NETFRAMEWORK
        [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
        private sealed class ReadOnlyFolder : IDisposable
        {
            private readonly string _folder;
            private readonly UnixFileMode _before;

            internal ReadOnlyFolder(string folder)
            {
                _folder = folder;
                _before = File.GetUnixFileMode(folder);
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            }

            public void Dispose() => File.SetUnixFileMode(_folder, _before);
        }
#endif
    }
}

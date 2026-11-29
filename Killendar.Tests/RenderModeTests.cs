using System;
using System.IO;
using Xunit;

namespace Killendar.Tests
{
    public sealed class RenderModeTests
    {
        // Forced software rendering made scrolling the What's new notes and other long views stutter
        // for every user. Software drawing is only for remote-control tools (RenderModeService).
        [Fact]
        public void StartupDrawsOnTheGpuUnlessARemoteToolIsRunning()
        {
            string app = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "App.xaml.cs"));
            Assert.Contains("Services.RenderModeService.Apply();", app);
            Assert.DoesNotContain("RenderMode.SoftwareOnly", app);
        }

        private static string FindRepositoryRoot()
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "Killendar.csproj"))) return directory.FullName;
            throw new DirectoryNotFoundException("Could not find the Killendar repository.");
        }
    }
}

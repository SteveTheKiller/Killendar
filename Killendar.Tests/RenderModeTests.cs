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

        // A graphics driver that hangs would leave Killendar running with no window (Shell/DrawingGuard.cs). The guard has to come
        // after every helper and command, which must not be ended, and before the first drawing, which is the grain.
        [Fact]
        public void AStartThatCannotDrawIsTriedOnceMoreWithoutTheGraphicsCard()
        {
            string app = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "App.xaml.cs"));
            int At(string line) { int at = app.IndexOf(line, StringComparison.Ordinal); Assert.True(at >= 0, line); return at; }
            int watch = At("DrawingGuard.Watch(e.Args,");
            Assert.True(At("DrawingGuard.TryOut();") < At("Controls.ThemeMotif.TryRunCacheBuilder("));
            Assert.True(At("Shutdown(Killendar.Cli.Program.Main(cliArgs));") < watch);
            Assert.True(watch < At("Controls.GrainTexture.Publish();"));
            // It runs later and must not hand the second try back to the graphics card.
            Assert.Contains("DrawingGuard.Again || RemoteControlDetected()",
                File.ReadAllText(Path.Combine(FindRepositoryRoot(), "Services", "RenderModeService.cs")), StringComparison.Ordinal);
        }

        // Only a start that opens the window may be ended. An update, an installation or a command never is.
        [Theory]
        [InlineData(true)]
        [InlineData(true, "--minimized")]
        [InlineData(true, "--demo")]
        [InlineData(true, "--lang-file", "fr.xaml")]
        [InlineData(true, "--update-failed", "1")]
        [InlineData(false, "/silent")]
        [InlineData(false, "/uninstall")]
        [InlineData(false, "/uninstall-silent")]
        [InlineData(false, "/remove-machine-conflict")]
        [InlineData(false, "--cli", "agenda")]
        [InlineData(false, "agenda")]
        [InlineData(false, "--build-motif-cache")]
        public void OnlyAStartWithAWindowIsWatched(bool watched, params string[] args) =>
            Assert.Equal(watched, KillerFamily.Shell.DrawingGuard.OpensAWindow(args, App.WindowSwitches));

        private static string FindRepositoryRoot()
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "Killendar.csproj"))) return directory.FullName;
            throw new DirectoryNotFoundException("Could not find the Killendar repository.");
        }
    }
}

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Killendar.Features.About;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>What 2.0.1 takes from KillerUI, where Killendar keeps its own copy of the service.</summary>
    public sealed class KitSync201Tests
    {
        /// <summary>The signature check can wait many seconds on a revocation server, so the About card
        /// comes up first and the publisher lands when the check is done.</summary>
        [Fact]
        public void AboutComesUpBeforeTheSignatureCheckIsDone()
        {
            KitTestHost.Sta(() =>
            {
                using var release = new ManualResetEventSlim();
                var real = AboutController.ReadSigner;
                var host = new Host();
                try
                {
                    AboutController.ReadSigner = () =>
                    {
                        release.Wait(TimeSpan.FromSeconds(10));
                        return (true, AppInfo.SignerName, "ABCD");
                    };
                    var clock = Stopwatch.StartNew();
                    new AboutController(host, new NoUpdates()).Show();

                    Assert.True(host.Shown);
                    Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), "The card waited for the signature check.");
                    Assert.False(host.AliasVisible);
                    Assert.Equal("Str_About_Computing", host.Publisher);

                    release.Set();
                    PumpUntil(() => host.Publisher == AppInfo.SignerName);
                    Assert.Equal(AppInfo.SignerName, host.Publisher);
                    Assert.True(host.AliasVisible);
                    Assert.Equal("ABCD", host.Thumbprint);
                }
                finally { AboutController.ReadSigner = real; host.Window.Close(); }
            }, needApp: true);
        }

        /// <summary>About on Linux reads the date from its own project, which takes it from Killendar.csproj.</summary>
        [Fact]
        public void TheLinuxProjectTakesTheReleaseDateFromTheWindowsOne()
        {
            string project = KitTestHost.Source(Path.Combine("Linux", "Killendar.Linux.csproj"));
            Assert.DoesNotMatch(@"Include=""ReleaseDate"" Value=""\d{4}-\d{2}-\d{2}""", project);
            Assert.Contains(@"ReadAllText('$(MSBuildThisFileDirectory)..\Killendar.csproj')", project);
        }

        /// <summary>The scroll shadow follows the edge fade unless a theme states its own strength, so 98SE,
        /// which has no fade, has no shadow either.</summary>
        [Theory]
        [InlineData("Dark", 1.0)]
        [InlineData("SE98", 0.0)]
        public void TheScrollShadowFollowsTheEdgeFade(string theme, double expected)
            => ScratchUiProcess.Run(typeof(EdgeShadowFixture), theme + "|" + expected.ToString(CultureInfo.InvariantCulture));

        /// <summary>An English time in an Arabic window reads "8:00 AM", not "AM 8:00".</summary>
        [Theory]
        [InlineData(FlowDirection.RightToLeft, false, FlowDirection.LeftToRight)]
        [InlineData(FlowDirection.RightToLeft, true, FlowDirection.RightToLeft)]
        [InlineData(FlowDirection.LeftToRight, false, FlowDirection.LeftToRight)]
        public void TheTimeBoxesReadTheWayTheClockIsWritten(FlowDirection window, bool clockReadsRightToLeft, FlowDirection expected)
            => Assert.Equal(expected, Killendar.Shell.MainWindow.TimeBoxDirection(window, clockReadsRightToLeft));

        private static void PumpUntil(Func<bool> done)
        {
            var clock = Stopwatch.StartNew();
            while (!done() && clock.Elapsed < TimeSpan.FromSeconds(10))
            {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);
                Thread.Sleep(10);
            }
        }

        private sealed class NoUpdates : IAboutUpdateOperations
        {
            public Task<string?> CheckAsync(Version? current) => Task.FromResult<string?>(null);
            public Task<string> DownloadAsync(string tag) => throw new NotSupportedException();
            public void StartSwap(string path, string version) => throw new NotSupportedException();
        }

        private sealed class Host : IAboutHost
        {
            public bool Shown { get; private set; }
            public Window Window { get; } = new();
            public string Loc(string key) => key;
            public void SetStatus(string text) { }
            public string Version { private get; set; } = "";
            public string ReleaseDate { private get; set; } = "";
            public string Publisher { get; set; } = "";
            public string Alias { private get; set; } = "";
            public bool AliasVisible { get; set; }
            public string Thumbprint { get; set; } = "";
            public string Sha256 { private get; set; } = "";
            public string UpdateText { private get; set; } = "";
            public bool UpdateVisible { private get; set; }
            public bool UpdateEnabled { private get; set; }
            public bool StartupUpdateCheck { private get; set; }
            public void ShowCard() => Shown = true;
        }
    }

    public sealed class EdgeShadowFixture
    {
        public void Run(string scenario)
        {
            var parts = scenario.Split('|');
            KitTestHost.Sta(() =>
            {
                _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var built = (ResourceDictionary)KitTestHost.CallStatic(typeof(ThemeManager), "CreateDictionary",
                    Enum.Parse(typeof(Theme), parts[0]), Accent.Blue)!;
                Assert.Equal(double.Parse(parts[1], CultureInfo.InvariantCulture), built["EdgeShadowOpacity"]);
            });
        }
    }
}

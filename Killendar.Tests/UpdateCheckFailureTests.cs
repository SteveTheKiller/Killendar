using System;
using System.Threading.Tasks;
using System.Windows;
using Killendar.Features.About;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>What the About card says about its own update check.</summary>
    public sealed class UpdateCheckFailureTests
    {
        [Fact]
        public void TheCardSaysWhenTheCheckFails() => WithCard(() => throw new InvalidOperationException("No connection."), host =>
        {
            Assert.True(host.UpdateVisible);
            Assert.False(host.UpdateEnabled);
            Assert.Equal("Str_About_CheckFailed", host.UpdateText);
        });

        [Fact]
        public void TheCardShowsNothingWhenThisIsTheLatestVersion() => WithCard(() => null, host => Assert.False(host.UpdateVisible));

        /// <summary>The card can be opened again without a connection. The update found before is still there to install.</summary>
        [Fact]
        public void AnUpdateAlreadyOnOfferStaysWhenALaterCheckFails()
        {
            int checks = 0;
            WithCard(() => checks++ == 0 ? "v9.0.0" : throw new InvalidOperationException("No connection."), host =>
            {
                host.Controller!.Show();
                Assert.True(host.UpdateVisible);
                Assert.True(host.UpdateEnabled);
                Assert.Equal("Str_About_UpdateAvailable", host.UpdateText);
            });
        }

        private static void WithCard(Func<string?> check, Action<CardHost> seen) => KitTestHost.Sta(() =>
        {
            var host = new CardHost();
            try
            {
                host.Controller = new AboutController(host, new Checks(check));
                host.Controller.Show();
                seen(host);
            }
            finally { host.Window.Close(); }
        }, needApp: true);

        private sealed class Checks(Func<string?> check) : IAboutUpdateOperations
        {
            // Answers at once, so the card is settled when Show returns.
            public Task<string?> CheckAsync(Version? current)
            {
                try { return Task.FromResult(check()); }
                catch (Exception failure) { return Task.FromException<string?>(failure); }
            }
            public Task<string> DownloadAsync(string tag) => throw new NotSupportedException();
            public void StartSwap(string path, string version) => throw new NotSupportedException();
        }

        private sealed class CardHost : IAboutHost
        {
            internal AboutController? Controller;
            public Window Window { get; } = new();
            public string Loc(string key) => key;
            public void SetStatus(string text) { }
            public string Version { private get; set; } = "";
            public string ReleaseDate { private get; set; } = "";
            public string Publisher { private get; set; } = "";
            public string Alias { private get; set; } = "";
            public bool AliasVisible { private get; set; }
            public string Thumbprint { private get; set; } = "";
            public string Sha256 { private get; set; } = "";
            public string UpdateText { get; set; } = "";
            public bool UpdateVisible { get; set; }
            public bool UpdateEnabled { get; set; } = true;
            public bool StartupUpdateCheck { private get; set; }
            public void ShowCard() { }
        }
    }
}

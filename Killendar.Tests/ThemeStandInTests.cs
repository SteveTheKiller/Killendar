using System;
using System.Collections.Generic;
using System.ComponentModel;
using Killendar.Features.About;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>While a Linux desktop asks for high contrast, Black shows in place of the saved theme. Nothing about
    /// that is saved, and the saved theme comes back when the desktop stops asking.</summary>
    [Collection("Calendar settings")]
    public sealed class ThemeStandInTests
    {
        private static void WithSettings(Dictionary<string, string> saved, Action body)
        {
            _ = System.IO.Packaging.PackUriHelper.UriSchemePack;   // the theme's font stacks are pack URIs
            var get = ThemeManager.GetSetting;
            var set = ThemeManager.SetSetting;
            ThemeManager.GetSetting = key => saved.TryGetValue(key, out string? value) ? value : null;
            ThemeManager.SetSetting = (key, value) => saved[key] = value;
            try
            {
                ThemeManager.Initialize();
                body();
            }
            finally
            {
                ThemeManager.StandIn(null);
                ThemeManager.GetSetting = get;
                ThemeManager.SetSetting = set;
                ThemeManager.Initialize();
            }
        }

        [Fact]
        public void AStandInShowsWithoutSavingAndTheSavedThemeComesBack()
        {
            var saved = new Dictionary<string, string> { ["Theme"] = "Light" };
            WithSettings(saved, () =>
            {
                ThemeManager.StandIn(Theme.Black);
                Assert.Equal(Theme.Black, ThemeManager.Current);
                Assert.Equal(Theme.Light, ThemeManager.Saved);
                Assert.Equal("Light", saved["Theme"]);

                ThemeManager.StandIn(null);
                Assert.Equal(Theme.Light, ThemeManager.Current);
            });
        }

        [Fact]
        public void PickingAThemeDuringAStandInSavesItAndEndsTheStandIn()
        {
            var saved = new Dictionary<string, string> { ["Theme"] = "Dark" };
            WithSettings(saved, () =>
            {
                ThemeManager.StandIn(Theme.Black);
                ThemeManager.Apply(Theme.Light);
                Assert.Equal(Theme.Light, ThemeManager.Current);
                Assert.Equal("Light", saved["Theme"]);
            });
        }

        [Fact]
        public void TurningFilmGrainOnOrOffKeepsTheSavedThemeUnderAStandIn()
        {
            var saved = new Dictionary<string, string> { ["Theme"] = "Dark" };
            WithSettings(saved, () =>
            {
                bool grain = FilmGrain.Enabled;
                ThemeManager.StandIn(Theme.Black);
                FilmGrain.Set(!grain);
                FilmGrain.Set(grain);
                Assert.Equal(Theme.Black, ThemeManager.Current);
                Assert.Equal("Dark", saved["Theme"]);
            });
        }
    }

    /// <summary>What About says when the update helper does not start.</summary>
    public sealed class UpdateHandoffFailureTests
    {
        private static string Loc(string key) => key == "Str_About_UpdateFailed" ? "Failed: {0}" : key;

        [Fact]
        public void SayingNoToTheAdminPromptShowsNothing()
            => Assert.Null(AboutController.HandoffFailureText(new Win32Exception(1223), Loc));

        [Fact]
        public void AnyOtherFailureSaysWhatWentWrong()
            => Assert.Equal("Failed: disk full", AboutController.HandoffFailureText(new InvalidOperationException("disk full"), Loc));
    }
}

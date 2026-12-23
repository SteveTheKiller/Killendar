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
        [Fact]
        public void AStandInShowsWithoutSavingAndTheSavedThemeComesBack()
            => ScratchUiProcess.Run(typeof(ThemeStandInFixture), "comes back|Light");

        [Fact]
        public void PickingAThemeDuringAStandInSavesItAndEndsTheStandIn()
            => ScratchUiProcess.Run(typeof(ThemeStandInFixture), "picked|Dark");

        [Fact]
        public void TurningFilmGrainOnOrOffKeepsTheSavedThemeUnderAStandIn()
            => ScratchUiProcess.Run(typeof(ThemeStandInFixture), "grain|Dark");
    }

    /// <summary>Each case has a process of its own, because a theme change shows in the whole Application.</summary>
    public sealed class ThemeStandInFixture
    {
        public void Run(string scenario)
        {
            var parts = scenario.Split('|');
            KitTestHost.Themed(_ =>
            {
                var saved = new Dictionary<string, string> { ["Theme"] = parts[1] };
                ThemeManager.GetSetting = key => saved.TryGetValue(key, out string? value) ? value : null;
                ThemeManager.SetSetting = (key, value) => saved[key] = value;
                ThemeManager.Initialize();
                ThemeManager.StandIn(Theme.Black);

                if (parts[0] == "comes back") ComesBack(saved);
                else if (parts[0] == "picked") Picked(saved);
                else Grain(saved);
            });
        }

        private static void ComesBack(Dictionary<string, string> saved)
        {
            Assert.Equal(Theme.Black, ThemeManager.Current);
            Assert.Equal(Theme.Light, ThemeManager.Saved);
            Assert.Equal("Light", saved["Theme"]);

            ThemeManager.StandIn(null);
            Assert.Equal(Theme.Light, ThemeManager.Current);
        }

        private static void Picked(Dictionary<string, string> saved)
        {
            ThemeManager.Apply(Theme.Light);
            Assert.Equal(Theme.Light, ThemeManager.Current);
            Assert.Equal("Light", saved["Theme"]);
        }

        private static void Grain(Dictionary<string, string> saved)
        {
            bool grain = FilmGrain.Enabled;
            FilmGrain.Set(!grain);
            FilmGrain.Set(grain);
            Assert.Equal(Theme.Black, ThemeManager.Current);
            Assert.Equal("Dark", saved["Theme"]);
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

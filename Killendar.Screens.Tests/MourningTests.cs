using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>Mourning comes in eight colors, with lavender first. In seven of them the window is light and the calendar dark.</summary>
    public sealed class MourningTests
    {
        [Theory]
        [InlineData(null, "Purple")]
        [InlineData("Red", "Red")]
        [InlineData("Yellow", "Yellow")]
        public Task TheCalendarAndThePanelHaveTheirOwnWords(string? saved, string color) => Phone.Run(phone =>
        {
            Palette window = phone.App.Kit.P, page = window.Pane;
            Assert.Equal(("Mourning", color), (window.Theme, window.Accent));
            Assert.Equal(color == "Purple", ReferenceEquals(window, page));
            Assert.True(page.IsDark);
            Assert.Equal(color == "Purple", Palette.Contrast(Colors.White, window.Color("BackgroundBrush")) > 4.5);
            foreach (Palette one in new[] { window, page })
                foreach (string ground in new[] { "PaneBrush", "MenuBackgroundBrush", "BackgroundBrush" })
                    Assert.True(Palette.Contrast(one.Color("TextBrush"), one.Color(ground)) >= 4.5, $"words on {ground}");
            phone.Picture($"month-{color}");
            var date = phone.App.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Sunday, December 13, 2026");
            Assert.True(Palette.Contrast(((ISolidColorBrush)date.Foreground!).Color, page.Color("PaneBrush")) >= 4.5, "words on the calendar");
            phone.OpenPanel();
            phone.Picture($"panel-{color}");
            phone.App.CloseAll();
            Dialogs.Theme(phone.App);
            phone.Picture($"themes-{color}");
        }, () => { MonthTests.Busy(); Settings.Set("Theme", "Mourning"); if (saved != null) Settings.Set("MourningAccent", saved); Settings.Set("DarkAccent", "Orange"); });
    }
}

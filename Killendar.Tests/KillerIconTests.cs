using System.Collections.Generic;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>The file window's icons and the theme menu's switch for them. A picture that is missing from the app would
    /// show as Windows' own icon, without an error.</summary>
    [Collection("Calendar settings")]
    public sealed class KillerIconTests
    {
        [Fact]
        public void FilesFoldersAndDrivesHaveThemUntilTheyAreTurnedOff() => ScratchUiProcess.Run(typeof(KillerIconFixture));
    }

    public sealed class KillerIconFixture
    {
        public void Run() => KitTestHost.Themed(_ =>
        {
            var saved = new Dictionary<string, string>();
            ThemeManager.GetSetting = key => saved.TryGetValue(key, out string? value) ? value : null;
            ThemeManager.SetSetting = (key, value) => saved[key] = value;
            ThemeManager.Initialize();
            (string Path, bool IsFolder)[] shown = [("Work.kcal", false), ("trip.ics", false), (@"C:\some folder", true), (@"C:\", true)];

            foreach (var theme in new[] { Theme.Dark, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                foreach (var (path, isFolder) in shown)
                {
                    Assert.NotNull(KillerIcons.For(path, isFolder, 16));
                    Assert.Same(KillerIcons.For(path, isFolder, 16), ShellIcons.Small(path, isFolder));
                    Assert.NotNull(KillerIcons.For(path, isFolder, 32));
                    Assert.Same(KillerIcons.For(path, isFolder, 32), ShellIcons.Large(path, isFolder));
                }
            }

            KillerIcons.Set(false);
            Assert.Equal("0", saved["KillerIcons"]);
            foreach (var (path, isFolder) in shown)
            {
                Assert.Null(KillerIcons.For(path, isFolder, 16));
                Assert.NotNull(ShellIcons.Small(path, isFolder));
            }
        });
    }
}

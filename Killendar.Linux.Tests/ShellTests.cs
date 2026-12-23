using System.Reflection;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Killendar.Controls;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>What the Linux app takes from its command line and hands to the desktop.</summary>
    public sealed class ShellTests
    {
        [Fact]
        public Task ATranslationFileIsTakenOutOfTheCommandLine() => RealWindow.Run(_ =>
        {
            var before = LocaleManager.ExternalFile;
            try
            {
                Assert.Equal(["work.kcal"], App.TakeLangFile(["--lang-file", "fr.xaml", "work.kcal"]));
                Assert.Equal(Path.GetFullPath("fr.xaml"), LocaleManager.ExternalFile);
            }
            finally { LocaleManager.ExternalFile = before; }
        });

        [Fact]
        public Task TheShortcutsCardStartsBelowIts98SECaption() => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            var card = real.Named<Grid>("ShortcutsOverlay");
            try
            {
                foreach (var theme in new[] { Theme.SE98, Theme.Black })
                {
                    ThemeManager.Apply(theme);
                    Toggle();
                    await RealWindow.Until(() => card.IsVisible && card.Opacity == 1, "the shortcuts card");
                    var toggle = real.Named<Button>("KsViewList");
                    double top = Avalonia.VisualExtensions.TranslatePoint(toggle, default, real.Named<Grid>("ShortcutCardGrid"))!.Value.Y;
                    real.Shoot("shortcuts-" + theme);
                    if (theme == Theme.SE98) Assert.True(top >= 30, $"The view buttons start at {top}, under the 20 px caption.");
                    Toggle();
                    await RealWindow.Until(() => !card.IsVisible, "the card to go");
                }
            }
            finally { ThemeManager.Apply(before); }

            void Toggle() => typeof(MainWindow).GetMethod("ToggleShortcutsOverlay", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, null);
        });

        /// <summary>The menu is as wide as its longest name, so no language cuts one off.</summary>
        [Fact]
        public Task EveryThemeNameFitsTheMenuInEveryLanguage() => RealWindow.Run(async real =>
        {
            var before = (LocaleManager.Current, ThemeManager.Current);
            var menu = (ContextMenu)typeof(MainWindow).GetField("ThemeMenu", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(real.Window)!;
            var widest = (Width: 0.0, Language: Locale.EnUS);
            try
            {
                ThemeManager.Apply(Theme.TrashPolka);
                foreach (var language in Enum.GetValues<Locale>())
                {
                    await Open(language);
                    foreach (var row in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(menu).OfType<RadioButton>().Where(r => r.Tag is Theme))
                    {
                        var name = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(row).OfType<TextBlock>().First(t => t.Text == (string?)row.Content);
                        Assert.True(name.TextLayout.WidthIncludingTrailingWhitespace <= name.Bounds.Width + 0.5, $"{language}: {name.Text}");
                    }
                    if (menu.Bounds.Width > widest.Width) widest = (menu.Bounds.Width, language);
                    menu.Close();
                }
                await Open(widest.Language);
                RealWindow.Shoot(TopLevel.GetTopLevel(menu)!, "theme-menu-" + widest.Language);
                menu.Close();
            }
            finally { LocaleManager.Apply(before.Item1); ThemeManager.Apply(before.Item2); }

            async Task Open(Locale language)
            {
                LocaleManager.Apply(language);
                typeof(MainWindow).GetMethod("ThemeButton_Click", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, [real.Window, null]);
                await RealWindow.Until(() => menu.IsOpen && menu.Bounds.Width > 0 && menu.Opacity == 1, "the theme menu");
            }
        });

        [Fact]
        public void AFolderIsOpenedAndAFileIsSelectedInItsFolder()
        {
            string folder = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);
            Assert.Equal(("ShowFolders", folder), FolderView.Request(folder));
            Assert.Equal(("ShowItems", folder), FolderView.Request(Path.Combine(folder, "my calendar.kcal")));
        }

        [Fact]
        public Task ANewThemeFadesInOverTheOldOneAndLeavesNothingBehind() => RealWindow.Run(async real =>
        {
            var surface = (Control)real.Window.Content!;
            var layer = AdornerLayer.GetAdornerLayer(surface)!;
            int before = layer.Children.Count;
            bool applied = false;
            ThemeTransition.CrossFade(surface, () => applied = true);
            Assert.True(applied);
            Assert.Equal(before + 1, layer.Children.Count);
            ThemeTransition.CrossFade(surface, () => { });   // a second one takes the first one's place
            Assert.Equal(before + 1, layer.Children.Count);
            await RealWindow.Until(() => layer.Children.Count == before, "the fade to end");
        });

        // The fade's pictures lie over the window, so with the same theme on both sides nothing may move or turn around.
        [Theory]
        [InlineData(Avalonia.Media.FlowDirection.LeftToRight)]
        [InlineData(Avalonia.Media.FlowDirection.RightToLeft)]
        public Task TheFadeShowsTheWindowTheRightWayRound(Avalonia.Media.FlowDirection direction) => RealWindow.Run(async real =>
        {
            var surface = (Control)real.Window.Content!;
            var layer = AdornerLayer.GetAdornerLayer(surface)!;
            int before = layer.Children.Count;
            var was = real.Window.FlowDirection;
            try
            {
                real.Window.FlowDirection = direction;
                RealWindow.Settle();
                byte[] shown = Pixels();
                ThemeTransition.CrossFade(surface, () => { });
                byte[] during = Pixels();
                real.Shoot("fade-" + direction);
                double changed = shown.Zip(during).Count(p => Math.Abs(p.First - p.Second) > 40) / (double)shown.Length;
                Assert.True(changed < 0.01, $"{changed:P1} of the picture changed.");
                await RealWindow.Until(() => layer.Children.Count == before, "the fade to end");
            }
            finally { real.Window.FlowDirection = was; }

            byte[] Pixels()
            {
                RealWindow.Settle();
                using var frame = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(real.Window)!;
                using var held = frame.Lock();
                var bytes = new byte[held.RowBytes * held.Size.Height];
                System.Runtime.InteropServices.Marshal.Copy(held.Address, bytes, 0, bytes.Length);
                return bytes;
            }
        });
    }
}

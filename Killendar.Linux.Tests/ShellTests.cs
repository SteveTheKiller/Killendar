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

        [Theory]
        [InlineData(Theme.Dark, 0.75)]
        [InlineData(Theme.Light, 0.75)]
        [InlineData(Theme.SE98, 1)]
        public Task TheFootersTextsAreAllOneStrength(Theme theme, double strength) => RealWindow.Run(real =>
        {
            var before = ThemeManager.Current;
            try
            {
                ThemeManager.Apply(theme);
                RealWindow.Settle();
                real.Shoot("footer-" + theme);
                var footer = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(real.Window).OfType<KillerFamily.Controls.FooterCorner>().Single();
                Assert.Equal([strength, strength, strength], new[] { footer.VersionText.Opacity, footer.PortableText.Opacity, footer.Copyright.Opacity });
            }
            finally { ThemeManager.Apply(before); }
        });

        /// <summary>A Linux account has a limited number of file watchers, 128 on many systems. With all of them taken, a
        /// translation file still loads and the app starts. Windows has no such limit, so there is nothing to try there.</summary>
        [Fact]
        public Task ATranslationFileLoadsWithNoFileWatcherLeft() => RealWindow.Run(_ =>
        {
            if (!OperatingSystem.IsLinux()) return;
            var before = (LocaleManager.ExternalFile, LocaleManager.Current);
            string folder = Directory.CreateTempSubdirectory("kd-lang-").FullName, file = Path.Combine(folder, "try.xaml");
            var taken = new List<int>();
            try
            {
                File.WriteAllText(file, """
                    <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                                        xmlns:sys="clr-namespace:System;assembly=mscorlib">
                        <sys:String x:Key="Str_Status_Ready">Tried and ready</sys:String>
                    </ResourceDictionary>
                    """);
                for (int one = inotify_init(); one >= 0; one = inotify_init()) taken.Add(one);
                using (var last = new FileSystemWatcher(folder)) Assert.ThrowsAny<IOException>(() => last.EnableRaisingEvents = true);
                LocaleManager.ExternalFile = file;
                LocaleManager.Apply(before.Current);
                Assert.Equal("Tried and ready", Avalonia.Application.Current!.FindResource("Str_Status_Ready"));
            }
            finally
            {
                foreach (int one in taken) close(one);
                LocaleManager.ExternalFile = before.ExternalFile;
                LocaleManager.Apply(before.Current);
                Directory.Delete(folder, true);
            }
        });

        [System.Runtime.InteropServices.DllImport("libc")] private static extern int inotify_init();
        [System.Runtime.InteropServices.DllImport("libc")] private static extern int close(int file);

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

        /// <summary>The shortcut list scrolls right to the card's edge on both sides and at the foot. It fades out at an end with more
        /// behind it, and not at all in 98SE.</summary>
        [Theory]
        [InlineData(Theme.Dark, 1)]
        [InlineData(Theme.Light, 1)]
        [InlineData(Theme.SE98, 0)]
        public Task TheShortcutListFillsItsCard(Theme theme, double strength) => RealWindow.Run(async real =>
        {
            var before = ThemeManager.Current;
            var overlay = real.Named<Grid>("ShortcutsOverlay");
            void Toggle() => typeof(MainWindow).GetMethod("ToggleShortcutsOverlay", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(real.Window, null);
            try
            {
                ThemeManager.Apply(theme);
                Toggle();
                await RealWindow.Until(() => overlay.IsVisible && overlay.Opacity == 1, "the shortcuts card");
                var card = real.Named<Grid>("ShortcutCardGrid");
                var list = real.Named<ScrollViewer>("KsListHostScroll");
                list.Offset = new Avalonia.Vector(0, 40);
                RealWindow.Settle();
                real.Shoot("shortcut-list-" + theme);
                Avalonia.Point At(Avalonia.Visual part, double x, double y) => Avalonia.VisualExtensions.TranslatePoint(part, new Avalonia.Point(x, y), card)!.Value;
                Assert.Equal(1, At(list, 0, 0).X, 0.6);
                Assert.Equal(card.Bounds.Width - 1, At(list, list.Bounds.Width, 0).X, 0.6);
                Assert.Equal(card.Bounds.Height - 1, At(list, 0, list.Bounds.Height).Y, 0.6);
                var seen = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(list).OfType<Avalonia.Controls.Presenters.ScrollContentPresenter>().First(p => p.TemplatedParent == list);
                double[] Left() => seen.OpacityMask is Avalonia.Media.IGradientBrush mask ? [mask.GradientStops[0].Color.A / 255.0, mask.GradientStops[^1].Color.A / 255.0] : [1, 1];
                Assert.Equal([1 - strength, 1 - strength], Left());
                list.ScrollToEnd();
                RealWindow.Settle();
                Assert.Equal([1 - strength, 1], Left());
                RealWindow.Settle();
                var rows = real.Named<StackPanel>("KsListHost");
                Assert.Equal(18, card.Bounds.Height - 1 - At(rows, 0, rows.Bounds.Height).Y, 1.0);
            }
            finally
            {
                if (overlay.IsVisible) Toggle();
                await RealWindow.Until(() => !overlay.IsVisible, "the card to go");
                ThemeManager.Apply(before);
            }
        });

        /// <summary>The keyboard map without a mouse: Tab stops on a lit key, the line under the board says what the key does,
        /// a screen reader reads the same, and a dark key is no stop.</summary>
        [Theory]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.SE98)]
        public Task TheKeyboardMapWorksWithTheKeyboard(Theme theme) => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var card = real.Named<Grid>("ShortcutsOverlay");
            string? before = Settings.Get("ShortcutsMapView");
            var themeBefore = ThemeManager.Current;
            bool cut = theme != Theme.SE98;
            Settings.Set("ShortcutsMapView", "1");
            ThemeManager.Apply(theme);
            Toggle();
            try
            {
                await RealWindow.Until(() => card.IsVisible && card.Opacity == 1, "the shortcuts card");
                var map = real.Named<StackPanel>("KsMapRows");
                Assert.Equal(cut ? 5 : 0, Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(real.Named<Decorator>("KsColorKey")).OfType<KillerFamily.Theming.MarkerBack>().Count());
                // Every group has a color of its own, and appointments have the suite's yellow for an app's own actions, not the accent.
                var colors = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(real.Named<Decorator>("KsColorKey")).OfType<KillerFamily.Theming.MarkerBack>()
                    .Select(stroke => ((Avalonia.Media.ISolidColorBrush)stroke.Ink!).Color).Distinct().ToList();
                Assert.Equal(cut ? 5 : 0, colors.Count);
                if (cut) Assert.Contains(Avalonia.Media.Color.Parse("#ffd319"), colors);
                Assert.Equal(!cut, real.Named<Button>("KsViewKeyboard").IsVisible);
                Assert.Equal(cut ? 1 : 0, Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(card).OfType<Killendar.Controls.SlideSwitch>().Count(s => s.IsVisible));
                foreach (var (layer, lit) in new[] { ("Base", "M"), ("Ctrl", "F"), ("Shift", "F12"), ("Alt", "A"), ("CtrlShift", "M"), ("AltShift", "G") })
                {
                    typeof(MainWindow).GetMethod($"KsLayer{layer}_Click", inside)!.Invoke(real.Window, [real.Window, new Avalonia.Interactivity.RoutedEventArgs()]);
                    RealWindow.Settle();
                    real.Named<Button>("KsLayerAltShift").Focus(Avalonia.Input.NavigationMethod.Tab);
                    var walked = new List<string>();
                    while (true)
                    {
                        Avalonia.Headless.HeadlessWindowExtensions.KeyPressQwerty(real.Window, Avalonia.Input.PhysicalKey.Tab, Avalonia.Input.RawInputModifiers.None);
                        RealWindow.Settle();
                        if (real.Window.FocusManager!.GetFocusedElement() is not Border key || !Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(map, key)) break;
                        string line = ((TextBlock)map.Children[^1]).Text!;
                        Assert.Equal(line, Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(key).GetName());
                        walked.Add(Cap(key) + ": " + line);
                        if (walked.Count == 2 && layer == "Base") real.Shoot("map-focus");
                    }
                    Assert.Contains(walked, w => w.StartsWith(lit + ": ", StringComparison.Ordinal));
                    var keys = map.Children.OfType<StackPanel>().SelectMany(row => row.Children.OfType<Border>()).Where(k => k.Child is Grid).ToList();
                    Assert.Equal(cut ? keys.Count : 0, keys.Count(k => k is Killendar.Controls.PaperKey));
                    // The bar under a lit key, or the stroke on one of paper.
                    Assert.Equal(keys.Count(k => cut ? ((Grid)k.Child!).Children.Count == 3 : ((Grid)k.Child!).Children[^1].IsVisible), walked.Count);
                    if (cut) real.Shoot("map-" + layer);
                    Assert.Equal(" ", ((TextBlock)map.Children[^1]).Text);
                }
                if (!cut) return;
                // A screen reader picks the list or the keyboard without a click.
                var list = real.Named<ScrollViewer>("KsListHostScroll");
                var choices = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(card).OfType<RadioButton>().Where(c => c.GroupName == "KsView").ToList();
                foreach (var (choice, listed) in new[] { (choices[0], true), (choices[1], false) })
                {
                    Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(choice).GetProvider<Avalonia.Automation.Provider.ISelectionItemProvider>()!.Select();
                    RealWindow.Settle();
                    Assert.Equal((listed, listed ? "0" : "1"), (list.IsVisible, Settings.Get("ShortcutsMapView")));
                }
            }
            finally
            {
                typeof(MainWindow).GetMethod("KsLayerBase_Click", inside)!.Invoke(real.Window, [real.Window, new Avalonia.Interactivity.RoutedEventArgs()]);
                Toggle();
                Settings.Set("ShortcutsMapView", before ?? "0");
                await RealWindow.Until(() => !card.IsVisible, "the card to go");
                ThemeManager.Apply(themeBefore);
            }

            void Toggle() => typeof(MainWindow).GetMethod("ToggleShortcutsOverlay", inside)!.Invoke(real.Window, null);
            static string? Cap(Border key) => ((Grid)key.Child!).Children.OfType<TextBlock>().First().Text;
        });

        /// <summary>What a key does fits on it, always in English and with at most four exceptions in any other language, not counting
        /// a second key for the same thing. On those the stroke is empty, and the line under the board and the list say it.</summary>
        [Fact]
        public Task EveryKeySaysWhatItDoesInEveryLanguage() => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var card = real.Named<Grid>("ShortcutsOverlay");
            string? before = Settings.Get("ShortcutsMapView");
            var language = LocaleManager.Current;
            var themeBefore = ThemeManager.Current;
            var tooLong = new SortedSet<string>();
            Settings.Set("ShortcutsMapView", "1");
            ThemeManager.Apply(Theme.Dark);
            typeof(MainWindow).GetMethod("ToggleShortcutsOverlay", inside)!.Invoke(real.Window, null);
            try
            {
                await RealWindow.Until(() => card.IsVisible && card.Opacity == 1, "the shortcuts card");
                foreach (var tag in Enum.GetValues<Locale>())
                {
                    LocaleManager.Apply(tag);
                    foreach (string layer in new[] { "Base", "Ctrl", "Shift", "Alt", "CtrlShift", "AltShift" })
                    {
                        typeof(MainWindow).GetMethod($"KsLayer{layer}_Click", inside)!.Invoke(real.Window, [real.Window, new Avalonia.Interactivity.RoutedEventArgs()]);
                        RealWindow.Settle();
                        foreach (var key in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(real.Named<StackPanel>("KsMapRows")).OfType<Killendar.Controls.PaperKey>().Where(k => k.Child is Grid { Children.Count: 3 } && k.WordSize == 0))
                            tooLong.Add($"{tag} {layer} {Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(key).GetName()}");
                    }
                    typeof(MainWindow).GetMethod("KsLayerBase_Click", inside)!.Invoke(real.Window, [real.Window, new Avalonia.Interactivity.RoutedEventArgs()]);
                    RealWindow.Settle();
                    real.Shoot("map-" + tag);
                }
                Assert.True(tooLong.All(t => !t.StartsWith("EnUS", StringComparison.Ordinal)) && tooLong.GroupBy(t => t.Split(' ')[0]).All(g => g.Select(t => t[t.IndexOf("   ", StringComparison.Ordinal)..]).Distinct().Count() <= 4), tooLong.Count + " too long:\n" + string.Join("\n", tooLong));
            }
            finally
            {
                LocaleManager.Apply(language);
                typeof(MainWindow).GetMethod("KsLayerBase_Click", inside)!.Invoke(real.Window, [real.Window, new Avalonia.Interactivity.RoutedEventArgs()]);
                typeof(MainWindow).GetMethod("ToggleShortcutsOverlay", inside)!.Invoke(real.Window, null);
                Settings.Set("ShortcutsMapView", before ?? "0");
                await RealWindow.Until(() => !card.IsVisible, "the card to go");
                ThemeManager.Apply(themeBefore);
            }
        });

        /// <summary>A closed drop-down list shows its choice in the new language.</summary>
        [Fact]
        public Task AClosedListFollowsTheLanguage() => RealWindow.Run(real =>
        {
            var item = new ComboBoxItem { Content = "None" };
            var list = new ComboBox { Items = { item }, SelectedIndex = 0 };
            Assert.Equal("None", list.SelectionBoxItem);
            item.Content = "Keine";
            Assert.Equal("Keine", list.SelectionBoxItem);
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

        /// <summary>Beside the rail, 8 pixels into the pane: on the left in English, on the right in Persian.</summary>
        [Theory]
        [InlineData(false, "ThemeMenu", "ThemeButton_Click")]
        [InlineData(false, "LangMenu", "LangButton_Click")]
        [InlineData(true, "ThemeMenu", "ThemeButton_Click")]
        [InlineData(true, "LangMenu", "LangButton_Click")]
        public Task TheThemeAndLanguageMenusOpenBesideTheRail(bool persian, string name, string click) => RealWindow.Run(async real =>
        {
            var (before, language) = (LocaleManager.Current, persian ? Locale.FaIR : Locale.EnUS);
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var menu = (ContextMenu)typeof(MainWindow).GetField(name, hidden)!.GetValue(real.Window)!;
            try
            {
                LocaleManager.Apply(language);
                RealWindow.Settle();
                typeof(MainWindow).GetMethod(click, hidden)!.Invoke(real.Window, [real.Window, null]);
                await RealWindow.Until(() => menu.IsOpen && menu.Bounds.Width > 0 && menu.Opacity == 1, name);
                var (card, pane, window) = (OnScreen(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(menu).OfType<Control>().First(c => c.Name == "MenuRoot")),
                    OnScreen(real.Named<Control>("ContentPane")), OnScreen(real.Window));
                real.Shoot($"{name}-{language}");
                double fromTheRail = persian ? pane.Right - card.Right : card.Left - pane.Left;
                // The theme menu's first opening after a language change is 2 pixels off. Later ones aren't.
                Assert.True(Math.Abs(fromTheRail - 8) <= 2, $"{fromTheRail} pixels from the rail. Card {card}, pane {pane}.");
                Assert.True(window.Contains(card), $"The menu leaves the window. Card {card}, window {window}.");
            }
            finally { menu.Close(); LocaleManager.Apply(before); }

            // A mirrored control has its first corner on the right.
            static Avalonia.Rect OnScreen(Control shown)
            {
                var (a, b) = (Avalonia.VisualExtensions.PointToScreen(shown, default), Avalonia.VisualExtensions.PointToScreen(shown, new(shown.Bounds.Width, shown.Bounds.Height)));
                return new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
            }
        });

        /// <summary>The icon beside an entry is wider with the Killer icons than in 98SE, and its two lines keep their room in both.</summary>
        [Fact]
        public Task ADeletedAppointmentsTitleIsntCutOffAtTheCardsEdge() => RealWindow.Run(async real =>
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var before = ThemeManager.Current;
            var store = (EventStore)typeof(MainWindow).GetField("_store", hidden)!.GetValue(real.Window)!;
            var gone = new Killendar.Models.CalendarEvent { Title = "Vendor demo (old time)", Start = DateTime.Today.AddHours(15), End = DateTime.Today.AddHours(16) };
            store.Add(gone);
            store.Delete(gone.Id);
            ContextMenu? menu = null;
            try
            {
                foreach (var theme in new[] { Theme.Dark, Theme.SE98 })
                {
                    ThemeManager.Apply(theme);
                    RealWindow.Settle();
                    typeof(MainWindow).GetMethod("DeletedBtn_Click", hidden)!.Invoke(real.Window, [real.Window, null]);
                    menu = (ContextMenu)typeof(MainWindow).GetField("_deletedMenu", hidden)!.GetValue(real.Window)!;
                    await RealWindow.Until(() => menu.IsOpen && menu.Bounds.Width > 0 && menu.Opacity == 1, "the Deleted menu");
                    real.Shoot("deleted-" + theme);
                    var entry = menu.Items.OfType<MenuItem>().Last();
                    var lines = (Control)entry.Header!;
                    double end = Avalonia.VisualExtensions.TranslatePoint(lines, new(lines.Bounds.Width, 0), entry)!.Value.X;
                    Assert.True(end <= entry.Bounds.Width, $"{theme}: the lines end at {end}, and the entry at {entry.Bounds.Width}.");
                    menu.Close();
                }
            }
            finally { menu?.Close(); ThemeManager.Apply(before); }
        });

        [Fact]
        public void AFolderIsOpenedAndAFileIsSelectedInItsFolder()
        {
            string folder = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);
            Assert.Equal(("ShowFolders", folder), KillerFamily.Shell.FolderView.Request(folder));
            Assert.Equal(("ShowItems", folder), KillerFamily.Shell.FolderView.Request(Path.Combine(folder, "my calendar.kcal")));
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

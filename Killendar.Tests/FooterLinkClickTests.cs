using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Killendar.Services;
using Killendar.Shell;
using KillerFamily.Controls;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>The footer's version and PORTABLE links do what they say. The markup compiler writes no code for
    /// an attached Click on a static class; WPF connects it from the compiled markup when the window loads. A lost
    /// connection would give no error, so these ask the real window, not its markup.</summary>
    [Collection("Calendar settings")]
    public sealed class FooterLinkClickTests
    {
        [Theory]
        [InlineData("VersionClick")]
        [InlineData("VersionEnter")]
        [InlineData("VersionSpace")]
        [InlineData("PortableClick")]
        [InlineData("KeyboardStops")]
        public void TheFooterLinksAnswer(string scenario) => ScratchUiProcess.Run(typeof(FooterLinkClickFixture), scenario);

        /// <summary>The shortcuts card's keyboard map without a mouse. Killendar.Linux.Tests walks all of it with Tab.</summary>
        [Fact]
        public void ALitKeyOnTheMapAnswersTheKeyboard() => ScratchUiProcess.Run(typeof(FooterLinkClickFixture), "MapKeys");
    }

    public sealed class FooterLinkClickFixture
    {
        private const BindingFlags HiddenStatic = BindingFlags.NonPublic | BindingFlags.Static;
        private const BindingFlags HiddenInstance = BindingFlags.NonPublic | BindingFlags.Instance;

        public void Run(string scenario)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    System.IO.Packaging.PackUriHelper.Create(new Uri("file:///footer.html"));   // registers pack: before any theme code
                    Exercise(scenario);
                }
                catch (Exception ex) { failure = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(60000)) throw new TimeoutException("The footer link fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static void Exercise(string scenario)
        {
            string root = Path.Combine(TestScratch.Root, "footer-links", Guid.NewGuid().ToString("N"));
            string calendars = Path.Combine(root, "calendars");
            Directory.CreateDirectory(calendars);
            typeof(Settings).GetField("Dir", HiddenStatic)!.SetValue(null, root);
            typeof(Settings).GetField("FilePath", HiddenStatic)!.SetValue(null, Path.Combine(root, "settings.json"));
            typeof(Settings).GetField("_cache", HiddenStatic)!.SetValue(null, new System.Collections.Generic.Dictionary<string, string>
            {
                ["KillendarDataDir"] = calendars,
                ["ActiveKillendar"] = Path.Combine(calendars, "fixture.kcal"),
                ["CheckForUpdatesOnStartup"] = "0",
                ["CloseToTray"] = "0",
            });
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Killendar;component/" + resource, UriKind.Relative) });
            AppTheme.Configure();
            ThemeManager.GetSetting = Settings.Get;
            ThemeManager.SetSetting = Settings.Set;
            using var source = new HwndSource(new HwndSourceParameters("Killendar footer link fixture")
                { Width = 0, Height = 0, WindowStyle = unchecked((int)0x80000000) });
            var window = new MainWindow();
            try
            {
                var footer = (FooterCorner)window.FindName("FooterCell");
                var version = footer.VersionText;
                var portable = footer.PortableText;
                var about = (FrameworkElement)window.FindName("AboutOverlay");
                Assert.Equal(Visibility.Collapsed, about.Visibility);
                switch (scenario)
                {
                    case "VersionClick":
                        version.RaiseEvent(new RoutedEventArgs(FooterLink.ClickEvent, version));
                        Assert.Equal(Visibility.Visible, about.Visibility);
                        break;
                    case "VersionEnter":
                    case "VersionSpace":
                        version.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, scenario == "VersionEnter" ? Key.Enter : Key.Space)
                            { RoutedEvent = Keyboard.KeyDownEvent });
                        Assert.Equal(Visibility.Visible, about.Visibility);
                        break;
                    case "PortableClick":
                        // The click opens a modal dialog, so this stops at the handler it reaches.
                        Assert.Contains("Install_Click", ClickHandlers(portable));
                        break;
                    case "KeyboardStops":
                        foreach (var link in new[] { version, portable })
                            Assert.True(link.Focusable && KeyboardNavigation.GetIsTabStop(link), link.Text + " is not a Tab stop.");
                        break;
                    case "MapKeys":
                        typeof(MainWindow).GetMethod("BuildKeyboardMap", HiddenInstance)!.Invoke(window, null);
                        var map = (StackPanel)window.FindName("KsMapRows");
                        var line = (TextBlock)map.Children[map.Children.Count - 1];
                        var keys = map.Children.OfType<StackPanel>().SelectMany(row => row.Children.OfType<Border>()).Where(k => k.Child is Grid).ToList();
                        var lit = keys.Where(k => ((Grid)k.Child).Children[2].Visibility == Visibility.Visible).ToList();   // the bar under it
                        Assert.True(lit.Count > 10);
                        Assert.Equal(lit, keys.Where(k => k.Focusable));
                        foreach (var key in lit)
                        {
                            key.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, null, key) { RoutedEvent = Keyboard.GotKeyboardFocusEvent });
                            Assert.Equal(line.Text, System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(key).GetName());
                            Assert.NotEqual("", line.Text.Trim());
                            key.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, key, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
                            Assert.Equal(" ", line.Text);
                        }
                        break;
                    default: throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
                }
            }
            finally
            {
                app.Shutdown();
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }

        private static string[] ClickHandlers(UIElement element)
        {
            object? store = typeof(UIElement).GetProperty("EventHandlersStore", HiddenInstance)!.GetValue(element);
            var found = (RoutedEventHandlerInfo[]?)store?.GetType().GetMethod("GetRoutedEventHandlers")!.Invoke(store, new object[] { FooterLink.ClickEvent });
            return (found ?? Array.Empty<RoutedEventHandlerInfo>()).Select(h => h.Handler.Method.Name).ToArray();
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Killendar.Features;
using Killendar.Models;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Tests
{
    // The toolbar's captions keep the family sizes: 14 under an icon, 16 beside one or alone, with a gap above
    // an under-caption that is wider for Chinese, Japanese and Korean. The window is built but never shown.
    [Collection("Calendar settings")]
    public sealed class ToolbarCaptionTests
    {
        [Theory]
        [InlineData("Under", "EnUS", 14.0, 2.0)]
        [InlineData("Beside", "EnUS", 16.0, 0.0)]
        [InlineData("Only", "EnUS", 16.0, 0.0)]
        [InlineData("Under", "JaJP", 14.0, 5.0)]
        [InlineData("Under", "ZhTW", 14.0, 5.0)]
        [InlineData("Under", "KoKR", 14.0, 6.0)]
        public void CaptionsKeepTheFamilySizes(string labels, string locale, double size, double gap) =>
            ScratchUiProcess.Run(typeof(ToolbarCaptionFixture), FormattableString.Invariant($"{labels}|{locale}|{size}|{gap}"));
    }

    public sealed class ToolbarCaptionFixture
    {
        public void Run(string scenario)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    System.IO.Packaging.PackUriHelper.Create(new Uri("file:///calendar.html"));   // registers pack: before any theme code
                    var parts = scenario.Split('|');
                    var invariant = System.Globalization.CultureInfo.InvariantCulture;
                    Exercise(parts[0], parts[1], double.Parse(parts[2], invariant), double.Parse(parts[3], invariant));
                }
                catch (Exception ex) { failure = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(60000)) throw new TimeoutException("The toolbar caption fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static void Exercise(string labels, string locale, double size, double gap)
        {
            string root = Path.Combine(TestScratch.Root + @"\toolbar-captions", Guid.NewGuid().ToString("N"));
            string calendars = Path.Combine(root, "calendars");
            Directory.CreateDirectory(calendars);
            var settings = typeof(Settings);
            settings.GetField("Dir", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, root);
            settings.GetField("FilePath", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, Path.Combine(root, "settings.json"));
            settings.GetField("_cache", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, new Dictionary<string, string>
            {
                ["KillendarDataDir"] = calendars,
                ["ActiveKillendar"] = "Home.kcal",
                ["CheckForUpdatesOnStartup"] = "0",
                ["CloseToTray"] = "0",
                ["Theme"] = "Dark",
                ["ToolbarIconSize"] = "Large",
                ["ToolbarLabels"] = labels,
                [MainWindow.WhatsNewEnabledSetting] = "0",
            });
            var store = new EventStore();
            store.Open(Path.Combine(calendars, "Home.kcal"));
            store.Close();

            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Killendar;component/" + resource, UriKind.Relative) });
            AppTheme.Configure();
            ThemeManager.GetSetting = Settings.Get;
            ThemeManager.SetSetting = Settings.Set;
            ThemeManager.Apply(Theme.Dark);
            var language = (Locale)Enum.Parse(typeof(Locale), locale);
            if (language != Locale.EnUS) LocaleManager.Apply(language);
            WorkSchedule.Load(null, null);
            var window = new MainWindow();
            try
            {
                var button = (Button)window.FindName("ImportBtn");
                var caption = button.Content as TextBlock ?? ((Panel)button.Content).Children.OfType<TextBlock>().Last();
                Assert.Equal(size, caption.FontSize);
                Assert.Equal(gap, caption.Margin.Top);
            }
            finally { window.Close(); app.Shutdown(); }
        }
    }
}

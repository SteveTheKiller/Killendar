using System;
using System.Collections.Generic;
using System.IO;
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
    // The toolbar in the title bar, KillerScan's layout: wide, the toolbar and the view tabs ride in the
    // title bar and the open tab's foot covers the calendar card's top edge; narrow, the tabs move to their
    // own row over the card and still join it; stepping through the views never moves them; on 98SE the
    // toolbar keeps its row under the navy caption.
    [Collection("Calendar settings")]
    public sealed class TitleBarToolbarTests
    {
        [Theory]
        [InlineData("Dark")]
        [InlineData("SE98")]
        public void TheToolbarAndTabsSitWhereTheBarHasRoom(string theme) =>
            ScratchUiProcess.Run(typeof(TitleBarToolbarFixture), theme);
    }

    public sealed class TitleBarToolbarFixture
    {
        private static readonly string[] Views = ["Month", "Week", "Day", "Agenda", "Year"];

        public void Run(string theme)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { Exercise(theme); }
                catch (Exception ex) { failure = ex; }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(60000)) throw new TimeoutException("The title bar toolbar fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static void Exercise(string theme)
        {
            string root = Path.Combine(TestScratch.Root + @"\titlebar-toolbar", Guid.NewGuid().ToString("N"));
            string calendars = Path.Combine(root, "calendars");
            Directory.CreateDirectory(calendars);
            var settingsType = typeof(Settings);
            settingsType.GetField("Dir", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, root);
            settingsType.GetField("FilePath", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, Path.Combine(root, "settings.json"));
            settingsType.GetField("_cache", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, new Dictionary<string, string>
            {
                ["KillendarDataDir"] = calendars,
                ["ActiveKillendar"] = "Home.kcal",
                ["CheckForUpdatesOnStartup"] = "0",
                ["CloseToTray"] = "0",
                ["Theme"] = theme,
                ["ToolbarIconSize"] = "Small",
                ["ToolbarLabels"] = "None",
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
            ThemeManager.Apply((Theme)Enum.Parse(typeof(Theme), theme));
            WorkSchedule.Load(null, null);
            var window = new MainWindow();
            try
            {
                window.ShowInTaskbar = false;
                window.ShowActivated = false;
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Left = window.Top = -30000;
                window.Width = 1800;
                window.Height = 900;
                window.Show();
                window.Left = window.Top = -30000;
                Settle();
                var calendar = Field<CalendarController>(window, "_calendar");
                var toolbar = Named<Grid>(window, "ToolbarGrid");
                var band = Named<FrameworkElement>(window, "ViewTabBand");
                bool se98 = theme == "SE98";

                Assert.Same(se98 ? Named<object>(window, "CalendarArea") : Named<object>(window, "TitleToolbarHost"), toolbar.Parent);
                if (!se98)
                {
                    // The bar grew to hold the toolbar, and the drag band grew with it.
                    var row = Named<Grid>(window, "RootGrid").RowDefinitions[0];
                    Assert.True(row.ActualHeight >= Named<FrameworkElement>(window, "ToolbarLeft").ActualHeight,
                        $"title bar {row.ActualHeight} is shorter than the toolbar");
                    Assert.Equal(row.ActualHeight, System.Windows.Shell.WindowChrome.GetWindowChrome(window).CaptionHeight, 1);
                }

                // Wide: the tabs on the bar's right end in every view, each open tab covering the card's top edge.
                foreach (var view in Views)
                {
                    calendar.SelectView(view);
                    Settle();
                    Assert.Same(Named<object>(window, "ToolbarRight"), band.Parent);
                    AssertJoins(window, view);
                }

                // Narrow: their own row over the card, still joined.
                window.Width = 1000;
                Settle();
                foreach (var view in Views)
                {
                    calendar.SelectView(view);
                    Settle();
                    Assert.Same(Named<object>(window, "ViewTabRow"), band.Parent);
                    AssertJoins(window, view);
                }

                // Wide again: back on the bar.
                window.Width = 1800;
                Settle();
                Assert.Same(Named<object>(window, "ToolbarRight"), band.Parent);
            }
            finally
            {
                window.Close();
                app.Shutdown();
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }

        /// <summary>The open view's tab stands 2px into the card, over its top edge rows.</summary>
        private static void AssertJoins(MainWindow window, string view)
        {
            var tab = Named<FrameworkElement>(window, "Tab" + view);
            var card = Named<FrameworkElement>(window, "ContentPane");
            var root = (FrameworkElement)window.Content;
            double foot = tab.TranslatePoint(new Point(0, tab.ActualHeight), root).Y;
            double top = card.TranslatePoint(new Point(0, 0), root).Y;
            Assert.True(Math.Abs(foot - top - 2) < 0.6, $"{view}: the open tab's foot is at {foot}, the card's top at {top}");
        }

        private static void Settle()
        {
            for (int i = 0; i < 6; i++)
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        private static T Named<T>(MainWindow window, string name) => (T)window.FindName(name)!;

        private static T Field<T>(object owner, string name) =>
            (T)owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(owner)!;
    }
}

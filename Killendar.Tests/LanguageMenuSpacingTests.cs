using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using Killendar.Controls;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    // The language menu reads its row spacing from the theme when it builds. Only 98SE states its
    // own, so every other theme needs the default or the menu throws as it opens.
    [Collection("Calendar settings")]
    public sealed class LanguageMenuSpacingTests
    {
        [Fact]
        public void EveryThemeGivesTheLanguageMenuItsRowSpacing()
            => ScratchUiProcess.Run(typeof(LanguageMenuSpacingFixture));
    }

    public sealed class LanguageMenuSpacingFixture
    {
        public void Run()
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    System.IO.Packaging.PackUriHelper.Create(new Uri("file:///language.html"));
                    Check();
                }
                catch (Exception ex) { failure = ex; }
                finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The language menu spacing check exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static void Check()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml" })
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("/Killendar;component/" + resource, UriKind.Relative),
                    });
                AppTheme.Configure();
                var missing = new List<string>();
                foreach (Theme theme in Enum.GetValues(typeof(Theme)))
                {
                    ThemeManager.Apply(theme);
                    try
                    {
                        _ = LanguageMenu.RowMargin;
                        _ = LanguageMenu.RowPadding(0, 0);
                    }
                    catch (ResourceReferenceKeyNotFoundException ex) { missing.Add(theme + ": " + ex.Key); }
                }
                Assert.Empty(missing);
            }
            finally { app.Shutdown(); }
        }
    }
}

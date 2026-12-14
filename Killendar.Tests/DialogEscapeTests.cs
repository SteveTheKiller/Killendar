using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Killendar.Controls;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>Escape closes every dialog, and in an inline rename it cancels only the rename.
    /// The dialogs are never shown: the keys are raised on them directly.</summary>
    [Collection("Calendar settings")]
    public sealed class DialogEscapeTests
    {
        [Theory]
        [InlineData("categories")]
        [InlineData("killendars")]
        [InlineData("password")]
        [InlineData("reminders")]
        [InlineData("categories rename")]
        [InlineData("killendars rename")]
        public void EscapeClosesTheDialogAndCancelsARenameFirst(string scenario)
            => ScratchUiProcess.Run(typeof(DialogEscapeFixture), scenario);
    }

    public sealed class DialogEscapeFixture
    {
        public void Run(string scenario)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { Exercise(scenario); }
                catch (Exception ex) { failure = ex; }
                finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(60000), "The Escape fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static void Exercise(string scenario)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("/Killendar;component/" + resource, UriKind.Relative)
                });
            string folder = Path.Combine(TestScratch.Root, "escape-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var store = new EventStore();
            try
            {
                EventStore.SetDataDir(folder);
                EventStore.SetActive(EventStore.CreateKillendar("Original"));
                store.Open(Path.Combine(folder, "categories.kcal"));
                Window dialog = scenario.Split(' ')[0] switch
                {
                    "categories" => new CategoriesDialog(store),
                    "killendars" => new KillendarsDialog(),
                    "password" => new PasswordDialog("Title", "Prompt", "OK"),
                    _ => new RemindersWindow(),
                };
                bool closed = false;
                dialog.Closing += (_, _) => closed = true;

                if (scenario.EndsWith("rename", StringComparison.Ordinal))
                {
                    var list = (ListBox)dialog.FindName(scenario.StartsWith("cat", StringComparison.Ordinal) ? "CategoryList" : "KcList");
                    list.SelectedIndex = 0;
                    Press(list, Key.F2);
                    var row = (Panel)((ListBoxItem)list.SelectedItem).Content;
                    Press(Assert.Single(row.Children.OfType<TextBox>()), Key.Escape);
                    Assert.False(closed, "Escape in the rename box closed the dialog.");
                    Assert.Empty(((Panel)((ListBoxItem)list.SelectedItem).Content).Children.OfType<TextBox>());
                }

                Press(dialog, Key.Escape);
                Assert.True(closed, "Escape did not close the dialog.");
            }
            finally
            {
                store.Close();
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { /* best effort */ }
            }
        }

        private static void Press(UIElement target, Key key)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, new FakeSource(), 0, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            target.RaiseEvent(args);
            if (args.Handled) return;
            args.RoutedEvent = Keyboard.KeyDownEvent;
            target.RaiseEvent(args);
        }

        /// <summary>A key event needs a source; this one has no window behind it.</summary>
        private sealed class FakeSource : PresentationSource
        {
            public override Visual? RootVisual { get => null; set { } }
            public override bool IsDisposed => false;
            protected override CompositionTarget? GetCompositionTargetCore() => null;
        }
    }
}

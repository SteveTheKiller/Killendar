using System.Reflection;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Features;
using Killendar.Models;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>The Animations box in App Settings, and what fades or slides with it.</summary>
    public sealed class AnimationsTests
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;
        private static T Field<T>(object owner, string name) => (T)owner.GetType().GetField(name, Inside)!.GetValue(owner)!;
        private static object? Call(object owner, string name, params object?[] with) => owner.GetType().GetMethod(name, Inside)!.Invoke(owner, with);

        /// <summary>Slow, so a busy computer can't skip a whole fade, and back to normal after the test.</summary>
        private static Task Slowly(Func<RealWindow, Task> test) => RealWindow.Run(async real =>
        {
            Anim.Speed = 0.3;
            try { await test(real); }
            finally { Anim.Speed = 1; AnimationSwitch.On = true; }
        });

        [Fact]
        public Task TheBoxIsOnAndSavesWhatIsPicked() => Slowly(async real =>
        {
            Assert.True(Anim.Enabled);
            foreach (bool on in new[] { false, true })
            {
                bool? shown = null, stayed = null;
                Avalonia.Threading.DispatcherTimer.RunOnce(() =>
                {
                    var dialog = Field<AppSettingsDialog>(real.Window, "_appSettings");
                    var box = dialog.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Name == "AnimationsBox");
                    shown = box.IsChecked;
                    RealWindow.Shoot(dialog, "settings-animations-" + (on ? "off" : "on"));
                    box.Focus();
                    dialog.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
                    dialog.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
                    dialog.Close();
                    stayed = dialog.IsVisible;
                }, TimeSpan.FromMilliseconds(200));
                real.Window.ShowAppSettings();
                Assert.Equal(!on, shown);
                Assert.Equal(on, Anim.Enabled);
                Assert.Equal(on ? "1" : "0", Settings.Get("Animations"));
                Assert.Equal(on, stayed);   // the window fades out only with animations on
            }
            await Task.CompletedTask;
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task OneThemeFadesIntoTheNext(bool on) => Slowly(async real =>
        {
            AnimationSwitch.On = on;
            var page = (Control)real.Window.Content!;
            bool Fading() => AdornerLayer.GetAdornerLayer(page)!.Children.Any(c => AdornerLayer.GetAdornedElement(c) == page);
            var picker = Field<ThemePicker>(real.Window, "_themePicker");
            var before = ThemeManager.Current;
            try
            {
                bool applied = false;
                picker.ThemeChangeTransition!(() => { ThemeManager.Apply(Theme.Bruised); applied = true; });
                Assert.True(applied);
                Assert.Equal(on, Fading());
                await RealWindow.Until(() => !Fading(), "the end of the fade");
                picker.AccentChangeTransition!(() => ThemeManager.ApplyAccent(Theme.Dark, Accent.Blue));
                Assert.Equal(on, Fading());
                await RealWindow.Until(() => !Fading(), "the end of the accent's fade");
            }
            finally { ThemeManager.ApplyAccent(Theme.Dark, Accent.Red); ThemeManager.Apply(before); RealWindow.Settle(); }
        });

        public static TheoryData<string> Dialogs => new("settings", "search", "quick", "free", "killendars", "categories", "password", "reminders", "color");

        /// <summary>Every dialog fades out, and while it does, neither a key nor a click changes its answer.</summary>
        [Theory]
        [MemberData(nameof(Dialogs))]
        public Task DialogsFadeOut(string which) => Slowly(async real =>
        {
            foreach (bool on in new[] { true, false })
            {
                AnimationSwitch.On = on;
                var store = Field<EventStore>(real.Window, "_store");
                Window dialog = which switch
                {
                    "settings" => new AppSettingsDialog(),
                    "search" => new SearchDialog(store),
                    "quick" => new QuickAddDialog(),
                    "free" => new FreeTimeDialog((_, _) => []),
                    "killendars" => new KillendarsDialog(),
                    "categories" => new CategoriesDialog(store),
                    "password" => new PasswordDialog("Heading", "Detail", "OK"),
                    "reminders" => new RemindersWindow(),
                    _ => new ColorPickerDialog(null, Avalonia.Media.Colors.SteelBlue),
                };
                dialog.Show();
                RealWindow.Settle();
                await RealWindow.Until(() => dialog.Opacity == 1, "the dialog to be there");
                if (dialog is PasswordDialog) dialog.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                else dialog.Close();
                Assert.Equal(on, dialog.IsVisible);
                if (on)
                {
                    dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                    Assert.False(((Control)dialog.Content!).IsHitTestVisible);
                    await RealWindow.Until(() => dialog.Opacity < 0.9 || !dialog.IsVisible, "the fade");
                    await RealWindow.Until(() => !dialog.IsVisible, "the window to close");
                }
                if (dialog is PasswordDialog asked) Assert.True(asked.Confirmed);
            }
        });

        /// <summary>Locking hides the calendar at once, so a dialog with appointments in it can't take its time.</summary>
        [Fact]
        public Task LockingClosesDialogsAtOnce() => Slowly(async real =>
        {
            var dialog = new SearchDialog(Field<EventStore>(real.Window, "_store")) { Owner = real.Window };
            dialog.Show(real.Window);
            RealWindow.Settle();
            Call(real.Window, "CloseDialogsAtOnce");
            Assert.False(dialog.IsVisible);
            await Task.CompletedTask;
        });

        /// <summary>A reminder that comes due while the reminder window fades out gets a window of its own.</summary>
        [Fact]
        public Task AReminderDuringTheFadeIsShown() => Slowly(async real =>
        {
            var first = (RemindersWindow)Call(real.Window, "ReminderWindow")!;
            RealWindow.Settle();
            first.Close();
            var second = (RemindersWindow)Call(real.Window, "ReminderWindow")!;
            try
            {
                Assert.NotSame(first, second);
                await RealWindow.Until(() => !first.IsVisible, "the first window to close");
                Assert.True(second.IsVisible);
                Assert.Same(second, Call(real.Window, "ReminderWindow"));
            }
            finally { AnimationSwitch.On = false; second.Close(); }
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task ThePanelsPartsComeInWithoutAJump(bool on) => Slowly(async real =>
        {
            var editor = Field<AppointmentEditor>(real.Window, "_appointments");
            var view = (IAppointmentView)real.Window;
            var form = real.Named<ScrollViewer>("EditorScroll");
            var day = real.Named<ScrollViewer>("AgendaScroll");
            try
            {
                AnimationSwitch.On = false;
                ((ICalendarHost)real.Window).ShowDayAgenda(DateTime.Today, null);
                RealWindow.Settle();
                AnimationSwitch.On = on;

                Assert.True(editor.NewAt(DateTime.Today.AddHours(9)));
                Assert.Equal(on, form.Opacity < 1);
                await RealWindow.Until(() => form.Opacity == 1, "the form");

                view.ShowError("No");
                var error = real.Named<TextBlock>("SidebarError");
                Assert.Equal(on, error.Opacity < 1);
                await RealWindow.Until(() => error.Opacity == 1, "the error line");

                var rows = real.Named<StackPanel>("RepeatDetail");
                void Pick(int which)
                {
                    Call(real.Window, "BuildRepeatMenu");
                    ((MenuItem)Field<ContextMenu>(real.Window, "RepeatFreqMenu").Items[which]!).RaiseEvent(new(MenuItem.ClickEvent));
                }
                // Nothing waits before it looks: a frame can take longer here than the time between two, and then one wait lasts for the whole slide.
                var heights = new List<double>();
                void Saw(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs e) { if (e.Property == Avalonia.Visual.BoundsProperty) heights.Add(rows.Bounds.Height); }
                rows.PropertyChanged += Saw;
                Pick(1);
                Assert.True(rows.IsVisible);
                await RealWindow.Until(() => double.IsPositiveInfinity(rows.MaxHeight), "the repeat rows");
                RealWindow.Settle();
                double full = rows.Bounds.Height;
                rows.PropertyChanged -= Saw;
                var between = heights.Where(h => h > 1 && h < full - 1).ToList();
                Assert.True(full > 60 && (on ? between.Count > 2 && between[0] < full - 10 : between.Count == 0), $"{string.Join(", ", heights)} of {full}");
                Assert.False(rows.ClipToBounds);

                Pick(0);
                Assert.Equal(on, rows.IsVisible);
                await RealWindow.Until(() => !rows.IsVisible, "the repeat rows to go");
                // Picked again on the way out: they stay.
                Pick(1); Pick(0); Pick(1);
                await RealWindow.Until(() => double.IsPositiveInfinity(rows.MaxHeight), "the repeat rows again");
                RealWindow.Settle();
                Assert.Equal(full, rows.Bounds.Height, 1);
                Assert.True(rows.IsVisible);

                editor.Clear();
                Call(real.Window, "ShowDayAgenda", DateTime.Today, null);
                Assert.Equal(on, day.Opacity < 1);
                await RealWindow.Until(() => day.Opacity == 1, "the day's list");
            }
            finally { editor.Clear(); ((ISecurityHost)real.Window).CloseSidebar(); AnimationSwitch.On = false; RealWindow.Settle(); }
        });
    }
}

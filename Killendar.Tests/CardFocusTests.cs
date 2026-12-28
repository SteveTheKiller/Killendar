using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Killendar.Features;
using Killendar.Shell;
using Killendar.Views;
using Xunit;

namespace Killendar.Tests
{
    // The keyboard shortcuts and About give the keyboard back when they close, and their focus ring goes with them
    // (Controls/OverlayFocus.cs), in the real window.
    [Collection("Calendar settings")]
    public sealed class CardFocusTests
    {
        [Theory]
        [InlineData("CardFocusF1")]
        [InlineData("CardFocusF12")]
        public void AClosedCardLeavesNoFocusRing(string mode) => ScratchUiProcess.Run(typeof(HandPanFixture), mode);

        // Tab goes through each view. What it reaches has the ring, but nothing as large as a list or a day's column does.
        [Fact]
        public void NoPaneHasAFocusRing() => ScratchUiProcess.Run(typeof(HandPanFixture), "PaneFocus");
    }

    public sealed partial class HandPanFixture
    {
        private static void PaneFocus(MainWindow window, CalendarController calendar)
        {
            window.Activate();
            foreach (string name in new[] { "Month", "Week", "Day", "Agenda", "Year" })
            {
                calendar.SelectView(name);
                calendar.GoTo(new DateTime(2026, 12, 23));
                Settle();
                var reached = new System.Collections.Generic.HashSet<string>();
                bool column = false;
                int ringed = 0;
                for (int press = 0; press < 80; press++)
                {
                    SendKey(window, Key.Tab, down: true);
                    SendKey(window, Key.Tab, down: false);
                    Settle();
                    if (Keyboard.FocusedElement is not FrameworkElement at) continue;
                    reached.Add(at.GetType().Name);
                    var rings = Descendants(window).OfType<KillerFamily.Accessibility.FocusRing>().Where(ring => ring.IsVisible && !ring.ContrastOnly).ToList();
                    ringed += rings.Count;
                    foreach (var ring in rings)
                        Assert.True(ring.ActualHeight < 300, $"{name}: a frame {ring.ActualWidth:0} by {ring.ActualHeight:0} around {at.GetType().Name}");
                    if (at is not CalendarKeyboard.SlotCanvas || column) continue;
                    column = true;
                    Picture(window, "pane-focus-" + name);
                }
                Assert.True(ringed > 30,$"{name}: Tab showed {ringed} rings on {string.Join(", ", reached)}");
                Assert.Equal(name is "Week" or "Day", column);
            }
        }

        private static void Picture(Window window, string name)
        {
            if (Environment.GetEnvironmentVariable("KILLENDAR_SNAPSHOTS") is not { Length: > 0 } folder) return;
            // The rings lie in the window's own layer, beside its content.
            var all = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(window, 0);
            var drawn = new System.Windows.Media.Imaging.RenderTargetBitmap((int)all.ActualWidth, (int)all.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            drawn.Render(all);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(drawn));
            using var file = System.IO.File.Create(System.IO.Path.Combine(folder, name + ".png"));
            png.Save(file);
        }

        private static void CardFocus(MainWindow window, Key key)
        {
            var card = (UIElement)window.FindName(key == Key.F1 ? "ShortcutsOverlay" : "AboutOverlay");
            window.Activate();
            // First as right after the start, when the window itself has the keyboard, then with nothing having it.
            foreach (bool windowHasIt in new[] { true, false })
            {
                Keyboard.ClearFocus();
                if (windowHasIt) { FocusManager.SetFocusedElement(window, null!); Keyboard.Focus(window); }
                Assert.Equal(windowHasIt, ReferenceEquals(Keyboard.FocusedElement, window));
                Press(window, key);
                Wait(700);
                Assert.True(card.IsVisible, key + " opened no card");
                // On a link, which WPF leaves with the keyboard when it is hidden. A hidden button loses it by itself.
                var link = Descendants(card).OfType<TextBlock>().Where(text => text.IsVisible)
                    .SelectMany(text => text.Inlines.OfType<Hyperlink>()).First();
                link.Focus();
                Settle();
                Assert.Same(link, Keyboard.FocusedElement);
                Press(window, Key.Escape);
                Wait(900);
                Assert.False(card.IsVisible, "Escape closed no card");
                string has = Keyboard.FocusedElement?.GetType().Name ?? "nothing";
                Assert.True(Keyboard.FocusedElement == null || ReferenceEquals(Keyboard.FocusedElement, window),
                    $"{key}, {(windowHasIt ? "the window" : "nothing")} had the keyboard: {has} has it after the card closed");
                Assert.DoesNotContain(Descendants(window).OfType<UIElement>(),
                    part => part is KillerFamily.Accessibility.FocusRing && part.IsVisible);
            }
        }

        private static void Press(Window window, Key key)
        {
            var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            if (Keyboard.FocusedElement != null) { InputManager.Current.ProcessInput(press); return; }
            window.RaiseEvent(press);   // a key goes to what has the keyboard, and here nothing has it
            if (press.Handled) return;
            press.RoutedEvent = Keyboard.KeyDownEvent;
            window.RaiseEvent(press);
        }

        private static void Wait(int milliseconds)
        {
            for (var until = DateTime.UtcNow.AddMilliseconds(milliseconds); DateTime.UtcNow < until;) Settle();
        }
    }
}

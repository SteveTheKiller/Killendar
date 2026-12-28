using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Killendar.Shell;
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
    }

    public sealed partial class HandPanFixture
    {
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

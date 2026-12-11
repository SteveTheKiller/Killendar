using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Killendar.Controls
{
    /// <summary>Gives every TextBox, RichTextBox and PasswordBox in the app the family
    /// TextInputContextMenu (Controls.xaml) instead of the stock Windows Cut/Copy/Paste menu.
    /// Class handlers cover explicit styles and controls built in code. A box that sets its own
    /// ContextMenu keeps it.</summary>
    internal static class TextInputMenu
    {
        private static bool _registered;

        internal static void Register()
        {
            if (_registered) return;
            _registered = true;
            Register(typeof(TextBoxBase));
            Register(typeof(PasswordBox));
        }

        private static void Register(System.Type type)
        {
            EventManager.RegisterClassHandler(type, FrameworkElement.LoadedEvent,
                new RoutedEventHandler(Assign), handledEventsToo: true);
            // WPF may omit Loaded broadcasts for a subtree with no instance lifecycle handlers.
            // Assign before mouse or keyboard context actions, before the stock editor menu opens.
            EventManager.RegisterClassHandler(type, UIElement.PreviewMouseRightButtonDownEvent,
                new MouseButtonEventHandler(Assign), handledEventsToo: true);
            EventManager.RegisterClassHandler(type, Keyboard.PreviewKeyDownEvent,
                new KeyEventHandler((sender, e) =>
                {
                    if (e.Key == Key.Apps || e.Key == Key.F10 && (Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                        Assign(sender, e);
                }), handledEventsToo: true);
            EventManager.RegisterClassHandler(type, FrameworkElement.ContextMenuOpeningEvent,
                new ContextMenuEventHandler(FollowWindowDirection), handledEventsToo: true);
        }

        /// <summary>The card reads in the app's language, not the box's. A box that holds code or a
        /// log (ActivityLog) is pinned left to right for its text, and its card inherited that, so in
        /// Arabic it opened rightward with its rows laid out backward. Set each time it opens, so a
        /// language change after the first open is followed too.</summary>
        private static void FollowWindowDirection(object sender, ContextMenuEventArgs e)
        {
            if (sender is FrameworkElement box && box.ContextMenu is ContextMenu menu && Window.GetWindow(box) is Window window)
                menu.FlowDirection = window.FlowDirection;
        }

        private static void Assign(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement box || box.ContextMenu != null) return;
            box.SetResourceReference(FrameworkElement.ContextMenuProperty, "TextInputContextMenu");
        }
    }
}

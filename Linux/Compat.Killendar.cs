// What Killendar asks of WPF beyond the family compat layer in Kit. Each of these is a candidate for the Kit.
global using AutomationPeer = Avalonia.Automation.Peers.AutomationPeer;
global using AutomationControlType = Avalonia.Automation.Peers.AutomationControlType;
global using FrameworkElementAutomationPeer = KillerFamily.Compat.ElementPeer;
global using TextBlockAutomationPeer = KillerFamily.Compat.ElementPeer;
global using IInvokeProvider = Avalonia.Automation.Provider.IInvokeProvider;
global using Animatable = KillerFamily.Compat.Animatable;
global using DragStartedEventArgs = Avalonia.Input.VectorEventArgs;
global using UIElementCollection = Avalonia.Controls.Controls;
using System.Windows;
using Avalonia.Layout;
using System.Windows.Automation.Peers;
using System.Windows.Media.Animation;

namespace KillerFamily.Compat
{
    /// <summary>WPF's element peer as one of Avalonia's own, so a class with a peer of its own needs no other base class.</summary>
    public class ElementPeer(Avalonia.Controls.Control owner) : Avalonia.Automation.Peers.ControlAutomationPeer(owner)
    {
        /// <summary>Avalonia finds a pattern by the interfaces a peer implements; this one is only asked by the peers themselves.</summary>
        public virtual object? GetPattern(PatternInterface pattern) => null;
    }
    public class Freezable : AvaloniaObject;
    public abstract class Animatable : Freezable
    {
        protected virtual Freezable CreateInstanceCore() => throw new NotSupportedException();
        protected void BeginAnimation(AvaloniaProperty property, AnimationTimeline? slide) =>
            Animator.Run(this, property, slide, GetValue(property) is double now ? now : 0, at => SetValue(property, at));
    }

    /// <summary>WPF's password field: a text box that shows dots and gives its text as Password.</summary>
    public class PasswordBox : TextBox
    {
        // Its own theme, not the text box's.
        protected override Type StyleKeyOverride => typeof(PasswordBox);
        public PasswordBox() { PasswordChar = '●'; TextChanged += (_, _) => PasswordChanged?.Invoke(this, new RoutedEventArgs()); }
        public string Password { get => Text ?? ""; set => Text = value; }
        public event RoutedEventHandler? PasswordChanged;
    }

    /// <summary>Keeps a glyph's margin on its ink while its text or font changes.</summary>
    internal static class InkWatch
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, EventHandler<AvaloniaPropertyChangedEventArgs>> Watched = new();
        internal static void Stop(TextBlock text) { if (Watched.TryGetValue(text, out var on)) { text.PropertyChanged -= on; Watched.Remove(text); } text.ClearValue(Layoutable.MarginProperty); }
        internal static void Start(TextBlock text, Func<string, FontFamily, double, FontStyle, FontWeight, FontStretch, Thickness> offset)
        {
            Stop(text);
            void Fit() => text.Margin = offset(text.Text ?? "", text.FontFamily, text.FontSize, text.FontStyle, text.FontWeight, text.FontStretch);
            void On(object? s, AvaloniaPropertyChangedEventArgs e)
            {
                if (e.Property == TextBlock.TextProperty || e.Property == TextBlock.FontFamilyProperty || e.Property == TextBlock.FontSizeProperty || e.Property == TextBlock.FontStyleProperty || e.Property == TextBlock.FontWeightProperty || e.Property == TextBlock.FontStretchProperty) Fit();
            }
            text.PropertyChanged += On;
            Watched.Add(text, On);
            Fit();
        }
    }
    /// <summary>A category chip: Paint sets its colors, hover dims it, and the keyboard draws a ring.</summary>
    internal static class ChipLook
    {
        internal static ControlTemplate Template(Type target, double radius) => new(target) { Make = owner =>
        {
            var ring = new Border { IsHitTestVisible = false, CornerRadius = new(radius + 1), BorderThickness = new(1), Margin = new(-2) };
            WpfExtensions.SetResourceReference(ring, Border.BorderBrushProperty, "TextBrush");
            ring.Bind(Visual.IsVisibleProperty, owner.GetObservable(InputElement.IsFocusedProperty));
            var shown = new ContentPresenter { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            shown.Bind(ContentPresenter.ContentProperty, owner.GetObservable(ContentControl.ContentProperty));
            var face = new Border { CornerRadius = new(radius), Child = shown };
            face.Bind(Border.BackgroundProperty, owner.GetObservable(TemplatedControl.BackgroundProperty));
            face.Bind(Border.BorderBrushProperty, owner.GetObservable(TemplatedControl.BorderBrushProperty));
            face.Bind(Border.BorderThicknessProperty, owner.GetObservable(TemplatedControl.BorderThicknessProperty));
            face.Bind(Decorator.PaddingProperty, owner.GetObservable(TemplatedControl.PaddingProperty));
            var all = new Avalonia.Controls.Grid { Background = Brushes.Transparent, Children = { ring, face } };
            void Dim() => all.Opacity = owner.IsPointerOver ? 0.82 : 1;
            owner.PointerEntered += (_, _) => Dim(); owner.PointerExited += (_, _) => Dim();
            return all;
        } };
    }
    /// <summary>The color picker's wide eyedropper button: its face takes the hover fill, its icon keeps the accent.</summary>
    internal static class EyedropperLook
    {
        internal static ControlTemplate Template(IBrush hover) => new(typeof(Button)) { Make = owner =>
        {
            var shown = new ContentPresenter { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            shown.Bind(ContentPresenter.ContentProperty, owner.GetObservable(ContentControl.ContentProperty));
            var face = new Border { CornerRadius = new(4), Child = shown };
            face.Bind(Border.BorderBrushProperty, owner.GetObservable(TemplatedControl.BorderBrushProperty));
            face.Bind(Border.BorderThicknessProperty, owner.GetObservable(TemplatedControl.BorderThicknessProperty));
            void Paint() => face.Background = owner.IsPointerOver ? hover : owner.Background;
            owner.PointerEntered += (_, _) => Paint(); owner.PointerExited += (_, _) => Paint();
            Paint();
            return face;
        } };
    }
    /// <summary>Text in a menu row that takes the row's own highlight color.</summary>
    internal static class RowInk
    {
        internal static void Follow(TextBlock text, MenuItem row, string plain, string lit)
        {
            void Paint() => WpfExtensions.SetResourceReference(text, TextBlock.ForegroundProperty, row.IsSelected ? lit : plain);
            row.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Controls.MenuItem.IsSelectedProperty) Paint(); };
            Paint();
        }
    }
    /// <summary>Puts a file on the clipboard, so a file manager or a mail program can paste it.</summary>
    internal static class FileClipboard
    {
        internal static async void Set(Avalonia.Controls.Window from, string path)
        {
            if (from.Clipboard is not { } board || await from.StorageProvider.TryGetFileFromPathAsync(new Uri(path)) is not { } file) return;
            await Avalonia.Input.Platform.ClipboardExtensions.SetFileAsync(board, file);
        }
    }
    internal static class SpaceKey
    {
        internal static void Press(Avalonia.Controls.Control? on)
        {
            if (on == null) return;
            foreach (var routed in new RoutedEvent[] { InputElement.KeyDownEvent, InputElement.KeyUpEvent }) on.RaiseEvent(new KeyEventArgs { RoutedEvent = routed, Key = Key.Space, Source = on });
        }
    }
    public sealed class RoutedKey { internal static readonly RoutedKey PreviewDown = new(); }
    public enum PanningMode { VerticalOnly }
    public static class SystemFonts { public static FontFamily MessageFontFamily => FontFamily.Default; }
    public sealed class Visual3D;
    public static class KillendarExtensions
    {
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<KeyEventHandler, EventHandler<KeyEventArgs>> Keys = new();
        public static void AddHandler(this Interactive e, RoutedKey _, KeyEventHandler handler, bool handledEventsToo = false) =>
            e.AddHandler(InputElement.KeyDownEvent, Keys.GetValue(handler, h => (s, a) => h(s!, a)), RoutingStrategies.Tunnel, handledEventsToo);
        public static void RemoveHandler(this Interactive e, RoutedKey _, KeyEventHandler handler) { if (Keys.TryGetValue(handler, out var on)) e.RemoveHandler(InputElement.KeyDownEvent, on); }
        extension(System.Windows.Input.Keyboard) { public static RoutedKey PreviewKeyDownEvent => RoutedKey.PreviewDown; }
        extension(ScrollViewer viewer) { public PanningMode PanningMode { get => PanningMode.VerticalOnly; set { } } }
        extension(ScrollChangedEventArgs e) { public double ExtentHeightChange => e.ExtentDelta.Y; public double ViewportHeightChange => e.ViewportDelta.Y; public double VerticalChange => e.OffsetDelta.Y; }
        extension(TextBox box) { public double SelectionOpacity { get => 1; set { } } }
        extension(ListBoxItem item)
        {
            public EventHook<EventArgs> Selected { get => Picked(item, "selected", true); set { } }
            public EventHook<EventArgs> Unselected { get => Picked(item, "unselected", false); set { } }
        }
        private static EventHook<EventArgs> Picked(ListBoxItem item, string name, bool on) => new(item, name, handler =>
        {
            void On(object? s, AvaloniaPropertyChangedEventArgs a) { if (a.Property == ListBoxItem.IsSelectedProperty && a.NewValue is bool now && now == on) handler(s!, EventArgs.Empty); }
            item.PropertyChanged += On; return () => item.PropertyChanged -= On;
        });
        extension(Avalonia.Controls.Control e)
        {
            public EventHook<RoutedEventArgs> LostKeyboardFocus
            {
                get => new(e, "keylost", handler =>
                {
                    void On(object? s, RoutedEventArgs a) => handler(s!, a);
                    e.AddHandler(InputElement.LostFocusEvent, On); return () => e.RemoveHandler(InputElement.LostFocusEvent, On);
                });
                set { }
            }
            public EventHook<RequestBringIntoViewEventArgs> RequestBringIntoView
            {
                get => new(e, "intoview", handler =>
                {
                    void On(object? s, RequestBringIntoViewEventArgs a) => handler(s!, a);
                    e.AddHandler(Avalonia.Controls.Control.RequestBringIntoViewEvent, On); return () => e.RemoveHandler(Avalonia.Controls.Control.RequestBringIntoViewEvent, On);
                });
                set { }
            }
        }
        extension(Avalonia.Automation.Peers.AutomationPeer) { public static bool ListenerExists(AutomationEvents _) => true; }
        extension(System.Windows.Input.Keyboard) { public static bool IsKeyDown(Key key) => System.Windows.Input.Keyboard.Down.Contains(key); }
    }
}
namespace System.Windows.Automation { public sealed class ElementNotEnabledException() : InvalidOperationException("The element is not enabled."); }
namespace System.Windows.Media.Media3D { }
namespace KillerFamily.Theming
{
    /// <summary>Headings take the logo color; the raised edge it has on Windows needs a pixel shader.</summary>
    public sealed class HeadingAccent
    {
        public static readonly AttachedProperty<bool> EnabledProperty = AvaloniaProperty.RegisterAttached<HeadingAccent, TextBlock, bool>("Enabled");
        public static bool GetEnabled(TextBlock e) => e.GetValue(EnabledProperty);
        public static void SetEnabled(TextBlock e, bool value) => e.SetValue(EnabledProperty, value);
        static HeadingAccent() => EnabledProperty.Changed.AddClassHandler<TextBlock>((text, e) =>
        {
            if (e.NewValue is true) KillerFamily.Compat.WpfExtensions.SetResourceReference(text, TextBlock.ForegroundProperty, "AccentLogo");
            else text.ClearValue(TextBlock.ForegroundProperty);
        });
    }
}
namespace Killendar.Controls
{
    /// <summary>The frame is the app's own here, so there are no system corners or border to color.</summary>
    internal static class DwmChrome
    {
        internal static bool SetRoundedCorners(Window _, bool rounded) => false;
        internal static void SetThemeBorder(Window _) { }
    }
    /// <summary>The palette changes at once; the crossfade is not part of this port yet.</summary>
    internal static class ThemeTransition { internal static void CrossFade(Avalonia.Controls.Control surface, Action applyTheme) => applyTheme(); }
}
namespace Microsoft.Win32
{
    public enum SessionSwitchReason { SessionLock, SessionUnlock }
    public sealed class SessionSwitchEventArgs(SessionSwitchReason reason) : EventArgs { public SessionSwitchReason Reason => reason; }
    public delegate void SessionSwitchEventHandler(object sender, SessionSwitchEventArgs e);
    /// <summary>Only the lock is told; nothing here asks about the unlock.</summary>
    public static class SystemEvents
    {
        private static SessionSwitchEventHandler? _switch;
        static SystemEvents() => Killendar.ScreenLock.Locked += () => _switch?.Invoke(typeof(SystemEvents), new(SessionSwitchReason.SessionLock));
        public static event SessionSwitchEventHandler? SessionSwitch { add { _switch += value; Killendar.ScreenLock.Watch(); } remove => _switch -= value; }
    }
}
namespace Killendar.Controls
{
    /// <summary>Puts tooltips away before their window goes. Wayland wants a window's popups gone first; labwc ends the whole session over one left open.</summary>
    internal static class OpenTips
    {
        private static readonly List<Avalonia.Controls.Control> Shown = [];
        internal static void Watch()
        {
            Avalonia.Controls.ToolTip.IsOpenProperty.Changed.AddClassHandler<Avalonia.Controls.Control>((owner, change) =>
            {
                Shown.Remove(owner);
                if (change.NewValue is true) Shown.Add(owner);
            });
            Avalonia.Controls.Control.LoadedEvent.AddClassHandler<Avalonia.Controls.Window>((window, _) => { window.Closing -= Closing; window.Closing += Closing; });
        }
        private static void Closing(object? window, WindowClosingEventArgs e) => CloseOn((TopLevel)window!);
        internal static void CloseOn(TopLevel window)
        {
            foreach (var owner in Shown.ToArray())
                if (KillerFamily.Compat.ContextMenu.RootOf(owner) == window) Avalonia.Controls.ToolTip.SetIsOpen(owner, false);
        }
    }
}
namespace Killendar.Features
{
    /// <summary>How long nothing was typed or clicked in Killendar. Linux has no one way to ask about the other windows.</summary>
    internal static class IdleClock
    {
        private static readonly System.Diagnostics.Stopwatch Since = System.Diagnostics.Stopwatch.StartNew();
        internal static TimeSpan Elapsed => Since.Elapsed;
        internal static void Watch()
        {
            InputElement.KeyDownEvent.AddClassHandler<TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
            InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
            InputElement.PointerMovedEvent.AddClassHandler<TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
            InputElement.PointerWheelChangedEvent.AddClassHandler<TopLevel>((_, _) => Since.Restart(), RoutingStrategies.Tunnel, true);
        }
    }
}
namespace Killendar.Views
{
    /// <summary>A Month day's event list: a click gives it the keyboard and goes on to the day under it.</summary>
    internal sealed class DayScrollViewer : ScrollViewer
    {
        protected override Type StyleKeyOverride => typeof(ScrollViewer);
        protected override void OnPointerPressed(PointerPressedEventArgs e) { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) Focus(); }
    }
}

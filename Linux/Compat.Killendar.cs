// What Killendar asks of WPF beyond the family compat layer in Kit.
global using AutomationPeer = Avalonia.Automation.Peers.AutomationPeer;
global using AutomationControlType = Avalonia.Automation.Peers.AutomationControlType;
global using FrameworkElementAutomationPeer = KillerFamily.Compat.ElementPeer;
global using Animatable = KillerFamily.Compat.Animatable;
global using DragStartedEventArgs = Avalonia.Input.VectorEventArgs;
global using UIElementCollection = Avalonia.Controls.Controls;
global using static Killendar.InheritedNames;
using System.Windows;
using Avalonia.Layout;
using System.Windows.Automation.Peers;
using System.Windows.Media.Animation;

namespace KillerFamily.Compat
{
    public class Freezable : AvaloniaObject;
    public abstract class Animatable : Freezable
    {
        protected virtual Freezable CreateInstanceCore() => throw new NotSupportedException();
        protected void BeginAnimation(AvaloniaProperty property, AnimationTimeline? slide) =>
            Animator.Run(this, property, slide, GetValue(property) is double now ? now : 0, at => SetValue(property, at),
                () => GetValue(property), held => SetValue(property, held));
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
            var face = new Killendar.Controls.CutFace { CornerRadius = new(radius), Child = shown };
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
    /// <summary>Puts a file on the clipboard, so a file manager or a mail program can paste it. It fails with a reason when it can't.</summary>
    internal static class FileClipboard
    {
        internal static async Task Set(Avalonia.Controls.Window from, string path)
        {
            if (from.Clipboard is not { } board) throw new InvalidOperationException(Killendar.Services.LocaleManager.Loc("Str_About_DiagnosticsFailed"));
            if (await from.StorageProvider.TryGetFileFromPathAsync(new Uri(path)) is not { } file) throw new FileNotFoundException();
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
            // LostKeyboardFocus comes from the kit's Shell.cs.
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
namespace Killendar
{
    /// <summary>Properties every WPF element inherits, which the shared controls name without saying whose they are.</summary>
    internal static class InheritedNames
    {
        internal static AvaloniaProperty VisibilityProperty => KillerFamily.Compat.Wpf.VisibilityProperty;
        internal static AvaloniaProperty ToolTipProperty => Avalonia.Controls.ToolTip.TipProperty;
    }
}
namespace System.Windows.Media.Media3D { }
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
namespace Killendar.Views
{
    /// <summary>A Month day's event list: a click gives it the keyboard and goes on to the day under it. A notch of the wheel moves
    /// it 48 pixels, because the family's 120 (Linux/Kit/WheelNotch.cs) is more than a cell shows.</summary>
    internal sealed class DayScrollViewer : ScrollViewer
    {
        public DayScrollViewer() => AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            double height = Extent.Height - Viewport.Height;
            if (height <= 0 || e.Delta.Y == 0 || e.KeyModifiers != Avalonia.Input.KeyModifiers.None) return;
            Offset = Offset.WithY(Math.Clamp(Offset.Y - 48 * e.Delta.Y, 0, height));
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        protected override Type StyleKeyOverride => typeof(ScrollViewer);
        protected override void OnPointerPressed(PointerPressedEventArgs e) { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) Focus(); }
    }
}

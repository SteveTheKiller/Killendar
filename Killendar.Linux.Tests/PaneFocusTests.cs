using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerFamily.Accessibility;
using KillerFamily.Compat;
using Xunit;
using UserControl = Avalonia.Controls.UserControl;
using Window = Avalonia.Controls.Window;

namespace Killendar.Linux.Tests
{
    /// <summary>A pane never gets a frame around it when a key puts the keyboard there. Buttons and rows keep their ring.</summary>
    public sealed class PaneFocusTests
    {
        [Fact]
        public Task APaneHasNoFrameAndAButtonHasOne() => RealWindow.Run(_ =>
        {
            string[] rows = ["One", "Two"];
            var saidNone = new Pane(); saidNone.SaysNone();
            var button = new Button { Content = "Save" }; button.FocusVisualStyle = null;
            var list = new ListBox { ItemsSource = rows, SelectedIndex = 0 };
            Assert.False(Framed(new ScrollViewer { Focusable = true, Content = new Border { Height = 500 } }), "a scrolling page");
            Assert.False(Framed(new ListBox { Focusable = true }), "an empty list");
            Assert.False(Framed(new TreeView { Focusable = true, ItemsSource = rows }), "a tree");
            Assert.False(Framed(new DataGrid { Focusable = true }), "an empty table");
            Assert.False(Framed(new UserControl { Focusable = true, Content = "Page" }), "a page of its own");
            Assert.False(Framed(saidNone), "a drawn pane whose code says none");
            Assert.True(Framed(new Pane()), "a drawn control");
            Assert.True(Framed(button), "a button whose code says none");
            Assert.True(Framed(new CheckBox { Content = "On" }), "a check box");
            Assert.True(Framed(list, () => list.ContainerFromIndex(0)!), "the chosen row of a list");
        });

        private static bool Framed(Control control, Func<Control>? at = null)
        {
            var window = new Window { Width = 300, Height = 200, ShowInTaskbar = false, Content = control };
            window.Show();
            try
            {
                RealWindow.Settle();
                var target = at?.Invoke() ?? control;
                target.Focus(NavigationMethod.Tab);
                RealWindow.Settle();
                Assert.True(target.IsFocused, target.GetType().Name + " didn't take the keyboard.");
                return AdornerLayer.GetAdornerLayer(target)!.GetVisualDescendants().OfType<FocusRing>()
                    .Any(ring => ReferenceEquals(AdornerLayer.GetAdornedElement(ring), target) && ring.IsEffectivelyVisible);
            }
            finally { window.Close(); RealWindow.Settle(); }
        }

        private sealed class Pane : DrawnElement
        {
            public Pane() => Focusable = true;
            public void SaysNone() => FocusVisualStyle = null;
        }
    }
}

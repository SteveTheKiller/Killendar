using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Killendar.Controls;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>Decay, Delirium, Ectoplasm, Malaise and Sepulchre paint their surfaces with
    /// gradients, and Blood, Cyanotic and Greed their panes. The picker read every theme brush as a
    /// SolidColorBrush, so opening it (or arming Replace) under those themes threw.</summary>
    [Collection("Calendar settings")]
    public sealed class ColorPickerThemeBrushTests
    {
        private static readonly string[] Keys =
        {
            "SurfaceBrush", "AppBorderBrush", "InputBorderBrush", "PrimaryBrush", "BackgroundBrush",
            "MutedTextBrush", "RowSelectedBrush", "KeyCapBrush", "TextBrush",
        };

        [Fact]
        public void ThePickerOpensAndArmsReplaceUnderGradientThemeBrushes() => PickerUi.Run(() =>
        {
            var resources = Application.Current.Resources;
            var saved = new Dictionary<string, object?>();
            foreach (var key in Keys)
            {
                saved[key] = resources.Contains(key) ? resources[key] : null;
                resources[key] = new LinearGradientBrush(Colors.Black, Colors.DarkRed, 90);
            }
            try
            {
                var dialog = new ColorPickerDialog(null, Colors.SteelBlue);
                var replace = (System.Windows.Controls.Primitives.ToggleButton)Find(dialog, "Replace");
                foreach (bool armed in new[] { true, false })
                {
                    replace.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Assert.Equal(armed, replace.IsChecked);
                }
                dialog.Close();
            }
            finally
            {
                foreach (var pair in saved)
                    if (pair.Value == null) resources.Remove(pair.Key); else resources[pair.Key] = pair.Value;
            }
        });

        // The accent can't be told from the hovered gray in some themes, so the crosshair takes the words' color there.
        [Fact]
        public void TheCrosshairTakesTheTextColorUnderThePointer() => PickerUi.Run(() =>
        {
            var resources = Application.Current.Resources;
            var saved = resources.Contains("ChipAccentBrush") ? resources["ChipAccentBrush"] : null;
            var accent = new SolidColorBrush(Colors.Teal);
            resources["ChipAccentBrush"] = accent;
            try
            {
                var dialog = new ColorPickerDialog(null, Colors.SteelBlue);
                var eyedrop = (Button)Find(dialog, "Pick a color from anywhere on screen");
                Brush Crosshair() => ((Grid)eyedrop.Content).Children.OfType<System.Windows.Shapes.Rectangle>().First().Fill;
                void Move(RoutedEvent e) => eyedrop.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = e });
                Assert.Same(accent, Crosshair());
                Move(UIElement.MouseEnterEvent);
                Assert.Equal(dialog.TryFindResource("TextBrush"), Crosshair());
                Move(UIElement.MouseLeaveEvent);
                Assert.Same(accent, Crosshair());
                dialog.Close();
            }
            finally { if (saved == null) resources.Remove("ChipAccentBrush"); else resources["ChipAccentBrush"] = saved; }
        });

        private static FrameworkElement Find(DependencyObject root, string name)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is not DependencyObject d) continue;
                if (d is FrameworkElement fe && AutomationProperties.GetName(fe) == name) return fe;
                try { return Find(d, name); } catch (KeyNotFoundException) { }
            }
            throw new KeyNotFoundException(name);
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Killendar.Controls;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>98SE's color picker: the icon at the left edge of the blue band, sunken white fields and square corners, as in the
    /// other dialogs. In the other themes the name is as far in as the main window's. It runs in a process of its own, because a test
    /// host never ends once a whole theme was loaded in it. No window is shown.</summary>
    [Collection("Calendar settings")]
    public sealed class ColorPickerClassicLookTests
    {
        [Fact]
        public void TheColorPickerLooksLikeTheOtherDialogsOf98SE() => ScratchUiProcess.Run(typeof(ColorPickerClassicLookFixture));
    }

    public sealed class ColorPickerClassicLookFixture
    {
        public void Run() => KitTestHost.Themed(_ => Check(), seconds: 90);

        private static void Check()
        {
            Assert.Equal(new Thickness(4, 0, 0, 0), Band(Look(Theme.Dark)).Padding);
            Assert.Equal(new Thickness(4, 0, 0, 0), Band(Look(Theme.Exposure)).Padding);

            var classic = Look(Theme.SE98);
            Assert.Equal(new Thickness(1, 0, 2, 0), Band(classic).Padding);
            Assert.All(classic.OfType<Border>(), b => Assert.Equal(new CornerRadius(0), b.CornerRadius));
            Assert.All(classic.OfType<CutFace>(), f => Assert.Equal(new CornerRadius(0), f.CornerRadius));
            var fields = classic.OfType<TextBox>().ToList();
            Assert.Equal(4, fields.Count);
            foreach (var field in fields)
            {
                Assert.Equal(Colors.White, ((SolidColorBrush)field.Background).Color);
                var upper = Under(field).OfType<Border>().First(b => b.BorderThickness == new Thickness(1, 1, 0, 0));
                Assert.Equal(Color.FromRgb(0x80, 0x80, 0x80), ((SolidColorBrush)upper.BorderBrush).Color);
            }
        }

        private static Border Band(List<DependencyObject> all) => all.OfType<Border>().First(b => b.Cursor == DragCursors.Open);

        private static List<DependencyObject> Look(Theme theme)
        {
            ThemeManager.LoadDict(theme, Accent.Green);
            var content = (FrameworkElement)new ColorPickerDialog(null, Colors.SteelBlue).Content;
            content.Measure(new Size(300, 1000));
            content.Arrange(new Rect(content.DesiredSize));
            return Under(content).ToList();
        }

        private static IEnumerable<DependencyObject> Under(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var deeper in Under(child)) yield return deeper;
            }
        }
    }
}

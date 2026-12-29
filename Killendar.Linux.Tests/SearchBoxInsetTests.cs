using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>In 98SE every one-line text box has the same small inset. One that keeps room for a search icon keeps it there too,
    /// as on Windows, or the typed words lie on the icon.</summary>
    public sealed class SearchBoxInsetTests
    {
        [Theory]
        [InlineData(8, 8, 0, 0)]    // no icon
        [InlineData(26, 6, 20, 0)]  // the search icon in front
        [InlineData(6, 26, 0, 20)]  // a button behind the words
        public Task TypedWordsStayOffTheIcon(double left, double right, double moreLeft, double moreRight) => RealWindow.Run(real =>
        {
            var before = ThemeManager.Current;
            var box = new KillerFamily.Compat.TextBox { Text = "parser words", Padding = new Thickness(left, 0, right, 0), Width = 200 };
            var window = new Window { Content = box, Width = 300, Height = 100 };
            try
            {
                ThemeManager.Apply(Theme.SE98);
                box.Theme = (Avalonia.Styling.ControlTheme)Application.Current!.FindResource("DarkTextBox")!;
                window.Show(); RealWindow.Settle();
                var inset = (Thickness)Application.Current!.FindResource("CompactInputPadding")!;
                var words = box.GetVisualDescendants().OfType<ScrollViewer>().Single(v => v.Name == "PART_ScrollViewer").Margin;
                Assert.Equal(new Thickness(inset.Left + moreLeft, inset.Top, inset.Right + moreRight, inset.Bottom), words);
            }
            finally { window.Close(); ThemeManager.Apply(before); RealWindow.Settle(); }
        });

        /// <summary>KillerBench's search and KillerNotes' groups say where their words go, icon and all.</summary>
        [Fact]
        public Task ABoxWithItsOwnInsetKeepsIt() => RealWindow.Run(real =>
        {
            var before = ThemeManager.Current; var own = new Thickness(24, -1.5, 8, 0);
            var box = new KillerFamily.Compat.TextBox { Text = "parser words", Padding = new Thickness(26, 0, 6, 0), Width = 200 };
            var window = new Window { Content = box, Width = 300, Height = 100 };
            try
            {
                ThemeManager.Apply(Theme.SE98);
                box.Theme = (Avalonia.Styling.ControlTheme)Application.Current!.FindResource("DarkTextBox")!;
                window.Show(); RealWindow.Settle();
                box.Resources["CompactInputPadding"] = own; RealWindow.Settle();
                Assert.Equal(own, box.GetVisualDescendants().OfType<ScrollViewer>().Single(v => v.Name == "PART_ScrollViewer").Margin);
            }
            finally { window.Close(); ThemeManager.Apply(before); RealWindow.Settle(); }
        });
    }
}

using System.Windows;
using System.Windows.Controls;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>A file picker label reads the way its name does, so a name too long for it ends in "..." on the
    /// name's own last side, and it still starts where the names around it do.</summary>
    public sealed class PickerNameDirectionTests
    {
        private const string Arabic = "\u0627\u0644\u062A\u0642\u0631\u064A\u0631 \u0627\u0644\u0633\u0646\u0648\u064A";

        [Theory]
        [InlineData(Arabic, FlowDirection.LeftToRight, FlowDirection.RightToLeft)]
        [InlineData(Arabic, FlowDirection.RightToLeft, FlowDirection.RightToLeft)]
        [InlineData("Quarterly report", FlowDirection.RightToLeft, FlowDirection.LeftToRight)]
        [InlineData("Quarterly report", FlowDirection.LeftToRight, FlowDirection.LeftToRight)]
        // Digits read left to right. A name that mixes both ways and fits, or has nothing to read, keeps the window's direction.
        [InlineData("2026", FlowDirection.RightToLeft, FlowDirection.LeftToRight)]
        [InlineData(Arabic + ".kcal", FlowDirection.LeftToRight, FlowDirection.LeftToRight)]
        [InlineData("---", FlowDirection.RightToLeft, FlowDirection.RightToLeft)]
        public void ALabelReadsTheWayItsNameDoes(string name, FlowDirection window, FlowDirection expected) => KitTestHost.Sta(() =>
        {
            var label = new TextBlock { HorizontalAlignment = HorizontalAlignment.Left, TextTrimming = TextTrimming.CharacterEllipsis };
            var row = new Grid { FlowDirection = window, Width = 400, Height = 30 };
            row.Children.Add(label);
            BidiText.SetName(label, name);
            row.Measure(new Size(400, 30));
            row.Arrange(new Rect(0, 0, 400, 30));
            row.UpdateLayout();

            Assert.Equal(expected, label.FlowDirection);
            var edges = label.TransformToAncestor(row).TransformBounds(new Rect(label.RenderSize));
            Assert.Equal(0, edges.Left, 1);   // the row's own starting side
        });
    }
}

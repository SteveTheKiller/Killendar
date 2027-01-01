using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Killendar.Features;
using Killendar.Services;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>A heading's brush stroke reaches past its words, and nothing around it may cut that off.</summary>
    public sealed class HeadingStrokeTests
    {
        [Fact]
        public Task TheDateOfTheDaysPanelHasItsWholeStroke() => RealWindow.Run(async real =>
        {
            ThemeManager.Apply(Theme.Dark);
            ((ICalendarHost)real.Window).ShowDayAgenda(new DateTime(2027, 1, 5), null);
            for (int i = 0; i < 12; i++) { await Task.Delay(50); RealWindow.Settle(); }
            var date = real.Named<TextBlock>("SidebarTitle");
            Assert.True(date.Padding.Left > 5, "the date has no stroke");
            foreach (var around in date.GetVisualAncestors().OfType<Control>().TakeWhile(a => a.Name != "AppointmentSidebar").Where(a => a.ClipToBounds))
            {
                var stroke = new Rect(date.Bounds.Size).TransformToAABB(date.TransformToVisual(around)!.Value);
                Assert.True(new Rect(around.Bounds.Size).Inflate(0.5).Contains(stroke), $"{around.GetType().Name} of {around.Bounds.Size} cuts off the stroke at {stroke}");
            }
        });
    }
}

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>The small card that asks what to export is one of the family's cards: Windows 98's raised gray one without a round
    /// corner or a soft shadow in 98SE, and the round one with its shadow elsewhere.</summary>
    public sealed class ExportCardTests
    {
        [Theory]
        [InlineData(Theme.SE98)]
        [InlineData(Theme.Dark)]
        [InlineData(Theme.Light)]
        public Task TheExportCardIsTheFamilysCard(Theme theme) => RealWindow.Run(async real =>
        {
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var before = ThemeManager.Current;
            object transfer = typeof(MainWindow).GetField("_ics", inside)!.GetValue(real.Window)!;
            Avalonia.Controls.Primitives.Popup? card = null;
            try
            {
                ThemeManager.Apply(theme); RealWindow.Settle();
                transfer.GetType().GetMethod("Export", inside)!.Invoke(transfer, null);
                card = (Avalonia.Controls.Primitives.Popup)transfer.GetType().GetField("_scopePopup", inside)!.GetValue(transfer)!;
                await RealWindow.Until(() => card.IsOpen && card.Child is { Bounds.Width: > 0 }, "the export card");
                var parts = card.Child!.GetVisualDescendants().Prepend(card.Child!).ToList();
                RealWindow.Shoot(TopLevel.GetTopLevel(card.Child!)!, $"export-card-{theme}");

                // The outline is the outermost thing with an edge.
                var outline = parts.OfType<Border>().First(part => part.BorderThickness.Left > 0);
                Assert.Equal((CornerRadius)Application.Current!.FindResource("PanelCornerRadius")!, outline.CornerRadius);
                bool soft = parts.Any(part => part.Effect is DropShadowEffectBase { BlurRadius: > 0 });
                Assert.Equal(theme != Theme.SE98, soft);
            }
            finally
            {
                if (card != null) card.IsOpen = false;
                ThemeManager.Apply(before); RealWindow.Settle();
            }
        });
    }
}

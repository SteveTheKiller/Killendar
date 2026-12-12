using System;
using System.Runtime.CompilerServices;
using Xunit;

namespace Killendar.Tests
{
    // 98SE draws a selection at full strength with white words on it. WPF's older renderer paints that
    // selection over the words and ignores their color, which hides the selected text completely.
    public sealed class TextSelectionRenderingTests
    {
        [Fact]
        public void SelectedTextIsDrawnOnTopOfItsSelection()
        {
            RuntimeHelpers.RunClassConstructor(typeof(App).TypeHandle);
            Assert.True(AppContext.TryGetSwitch(
                "Switch.System.Windows.Controls.Text.UseAdornerForTextboxSelectionRendering", out bool paintsOver));
            Assert.False(paintsOver);
        }
    }
}

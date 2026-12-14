using Killendar.Features.About;
using Xunit;

namespace Killendar.Tests
{
    public sealed class AboutShaLinesTests
    {
        [Fact]
        public void ASha256IsShownAsTwoLinesOfTheSameLength()
            => Assert.Equal("0123456789abcdef0123456789abcdef\nfedcba9876543210fedcba9876543210",
                AboutController.InTwoLines("0123456789abcdef0123456789abcdeffedcba9876543210fedcba9876543210"));

        [Theory]
        [InlineData("(unavailable)")]
        [InlineData("Wird berechnet...")]
        [InlineData("")]
        public void WordsStayOnTheirLine(string text) => Assert.Equal(text, AboutController.InTwoLines(text));
    }
}

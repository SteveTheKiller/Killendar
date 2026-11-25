using Killendar.Features;
using Xunit;

namespace Killendar.Tests
{
    // KD-SEC-05: a calendar password long enough to stand up to offline guessing.
    public sealed class PasswordRulesTests
    {
        [Theory]
        [InlineData("", true)]
        [InlineData("a", true)]
        [InlineData("1234567", true)]
        [InlineData("12345678", false)]
        [InlineData("correct horse battery staple", false)]
        [InlineData("\U0001F512\U0001F512\U0001F512\U0001F512\U0001F512\U0001F512\U0001F512", true)]
        public void ShortPasswordsAreRefused(string password, bool tooShort)
            => Assert.Equal(tooShort, PasswordRules.TooShort(password));

        [Fact]
        public void MinimumIsEight()
            => Assert.Equal(8, PasswordRules.MinimumLength);
    }
}

using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Killendar.Controls;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    // Swedish and Korean are wired in every place the other languages are: the string file, the
    // culture, the Windows display language on first run, and the language menu row.
    public sealed class LocaleWiringTests
    {
        [Theory]
        [InlineData("sv-SE", "SvSE")]
        [InlineData("ko-KR", "KoKR")]
        [InlineData("ar", "Ar")]
        [InlineData("he-IL", "HeIL")]
        [InlineData("fa-IR", "FaIR")]
        [InlineData("ur-PK", "UrPK")]
        [InlineData("hi-IN", "HiIN")]
        [InlineData("id-ID", "IdID")]
        public void LocaleMapsToItsFileCultureAndMenuRow(string code, string name)
        {
            var locale = (Locale)Enum.Parse(typeof(Locale), name);
            Assert.Equal(code, LocaleManager.FileFor(locale));
            Assert.Equal(code, LocaleManager.CultureFor(locale).Name);
            Assert.Equal(locale, LocaleManager.LocaleForCulture(new CultureInfo(code)));

            var field = typeof(LanguageMenu).GetField("Languages", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(field);
            var rows = (((Locale Loc, string Name, string Code)[])field!.GetValue(null)!)
                .Select(row => (row.Loc, row.Code));
            Assert.Contains((locale, code), rows);
        }

        [Fact]
        public void KoreanFallsBackToMalgunGothicAndSwedishKeepsTheLatinStack()
        {
            Assert.Contains("Malgun Gothic", UiFontStack.For("ko-KR"));
            Assert.DoesNotContain("Malgun Gothic", UiFontStack.For("sv-SE"));
            Assert.Equal(UiFontStack.For("en-US"), UiFontStack.For("sv-SE"));
        }
    }
}

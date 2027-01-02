using System.Globalization;
using Avalonia.Media;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>Themes and texts, as the app reads them.</summary>
    public sealed class LookTests
    {
        // Every brush the screens ask for.
        private static readonly string[] Needed =
        [
            "BackgroundBrush", "PaneBrush", "SurfaceBrush", "InputFieldBrush", "TextBrush", "MutedTextBrush", "DimTextBrush", "PrimaryBrush", "OnPrimaryBrush",
            "AccentLogo", "RowHoverBrush", "SelectionBg", "SelectionFg", "MenuBackgroundBrush", "MenuBorderBrush", "MenuTextBrush", "CardBorderBrush",
            "InputBorderBrush", "PaneBorderBrush", "WarnBrush", "ChipBrush", "CalendarWeekendBrush", "CalendarOutsideMonthBrush", "PeriodLabelBrush",
        ];

        public static TheoryData<string, string> Looks()
        {
            var all = new TheoryData<string, string>();
            foreach (string theme in Palette.Themes)
                foreach (string accent in Palette.HasAccents(theme) ? Palette.Accents : ["Green"]) all.Add(theme, accent);
            return all;
        }

        [Theory]
        [MemberData(nameof(Looks))]
        public void EveryThemeHasWhatTheScreensAskForAndCanBeRead(string theme, string accent)
        {
            var palette = new Palette(theme, accent);
            Assert.Equal(theme, palette.Theme);
            foreach (string name in Needed) Assert.NotNull(palette[name]);
            Assert.True(Palette.Contrast(palette.Color("TextBrush"), palette.Color("PaneBrush")) >= 4.5, "text on the calendar");
            Assert.True(Palette.Contrast(palette.Color("TextBrush"), palette.Color("BackgroundBrush")) >= 4.5, "text on the panel");
            Assert.True(Palette.Contrast(palette.Color("OnPrimaryBrush"), palette.FillColor) >= 3, "text on a button");
            if (palette.IsCut)
            {
                Assert.True(Palette.Contrast(palette.Color("TextBrush"), palette.Color("MonthCardBrush")) >= 4.5, "text on a month's card");
                Assert.True(Palette.Contrast(palette.Color("TextBrush"), palette.Color("DayHeadBrush")) >= 4.5, "a day's name on its piece");
                double onPane = Palette.Contrast(palette.Color("PrimaryBrush"), palette.Color("PaneBrush"));
                Assert.True(Palette.Contrast(palette.Color("DayHeadTodayBrush"), palette.Color("DayHeadBrush")) >= Math.Min(3, onPane), "today reads worse on its piece than on the page");
                Assert.True(Palette.Contrast(palette.Color("TabMarkerTextBrush"), palette.Color("TabMarkerBrush")) >= 4.5, "the current month's name");
            }
            Assert.True(Palette.Contrast(palette.Color("TextBrush"), palette.Color("ChipBrush")) >= 4.5, "an appointment without a category");
            // These can be tapped to go to the month they are in.
            Assert.True(Palette.Contrast(palette.Color("OutsideMonthTextBrush"), palette.Color("CalendarOutsideMonthBrush")) >= 3, "a date of the month before or after");
        }

        // In Exposure a heading stands on paper in dark letters in every color, and a month's card is nearly black with a hint of the color.
        [Theory]
        [InlineData("Orange", "#080504")]
        [InlineData("Teal", "#040808")]
        public void ExposuresHeadingsStandOnPaperAndItsMonthsOnNearlyBlackCards(string accent, string card)
        {
            var palette = new Palette("Exposure", accent);
            Assert.Equal(Color.Parse("#C2B397"), palette.Color("TabMarkerBrush"));
            Assert.Equal(Color.Parse("#150D0A"), palette.Color("TabMarkerTextBrush"));
            Assert.Equal(Color.Parse(card), palette.Color("MonthCardBrush"));
        }

        // The colors are the ones in the Windows app's theme files, and for the calendar what Services/AppTheme.cs makes of them.
        [Theory]
        [InlineData("Dark", "Red", "PrimaryBrush", "#E25A55")]
        [InlineData("Dark", "Green", "PrimaryBrush", "#22BB56")]
        [InlineData("Dark", "Red", "PaneBrush", "#3A3A3A")]
        [InlineData("Dark", "Red", "InputFieldBrush", "#333333")]
        [InlineData("Dark", "Red", "ChipBrush", "#4A4A4A")]
        [InlineData("Dark", "Red", "CalendarOutsideMonthBrush", "#161616")]
        [InlineData("Dark", "Red", "CalendarWeekendBrush", "#38000000")]
        [InlineData("Dark", "Red", "PeriodLabelBrush", "#DD504B")]
        [InlineData("98SE", "Blue", "PaneBrush", "#FFFFFF")]
        [InlineData("98SE", "Blue", "InputFieldBrush", "#FFFFFF")]
        [InlineData("98SE", "Blue", "ChipBrush", "#D6D6EA")]
        [InlineData("98SE", "Blue", "CalendarOutsideMonthBrush", "#7A7A7A")]
        [InlineData("98SE", "Blue", "CalendarWeekendBrush", "#18000000")]
        [InlineData("TrashPolka", "Red", "PeriodLabelBrush", "#F2F2F2")]
        public void ColorsAreTheWindowsAppsOwn(string theme, string accent, string name, string color) =>
            Assert.Equal(Color.Parse(color), new Palette(theme, accent).Color(name));

        [Fact]
        public void TheAppStartsInTheWindowsAppsThemeAndAccent()
        {
            Assert.Equal("Dark", new Palette("Nonsense", "Red").Theme);
            Assert.Equal(("Red", "Green", "Red", "Blue"), (Palette.FirstAccent("Dark"), Palette.FirstAccent("Light"), Palette.FirstAccent("Black"), Palette.FirstAccent("98SE")));
        }

        [Fact]
        public void EveryLanguageFileIsOfferedAndOnlyThose()
        {
            string[] files = [.. typeof(Words).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("Strings/")).Select(n => n[8..^5]).Order()];
            Assert.Equal(files, Words.Languages.Select(l => l.File).Order());
            foreach (var (_, file) in Words.Languages) Assert.NotEqual(file, Words.NameOf(file));
        }

        private static Dictionary<string, string> PhoneTexts(string language)
        {
            using var stream = typeof(Words).Assembly.GetManifestResourceStream("PhoneStrings/" + language + ".xaml");
            Assert.NotNull(stream);
            System.Xml.Linq.XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            return System.Xml.Linq.XDocument.Load(stream).Root!.Elements().ToDictionary(e => (string)e.Attribute(x + "Key")!, e => e.Value);
        }

        public static TheoryData<string> OtherLanguages => [.. Words.Languages.Skip(1).Select(l => l.File)];

        // A language may say more texts in its own way than English has here.
        [Theory, MemberData(nameof(OtherLanguages))]
        public void EveryLanguageHasThePhonesOwnTexts(string language)
        {
            const char shortDash = (char)0x2013, longDash = (char)0x2014;
            var (english, texts) = (PhoneTexts("en-US"), PhoneTexts(language));
            Assert.Empty(english.Keys.Except(texts.Keys));
            Assert.All(texts.Values, text => Assert.False(string.IsNullOrWhiteSpace(text) || text.Contains(shortDash) || text.Contains(longDash) || text.Contains("TODO"), text));
            foreach (var (key, said) in english)
            {
                Assert.Equal((said.Contains("{0}"), said.Count(c => c == '{')), (texts[key].Contains("{0}"), texts[key].Count(c => c == '{')));
                if (said.Contains(' ')) Assert.NotEqual(said, texts[key]);
            }
            // They stand side by side on a notification.
            Assert.All(new[] { "Str_Phone_Snooze", "Str_Phone_SnoozeHour" }, key => Assert.InRange(texts[key].Length, 1, 24));
        }

        [Fact]
        public void TextsComeInTheLanguageWithoutTheDesktopsShortcuts()
        {
            var english = new Words("EnUS");
            Assert.Equal("Duplicate", english.Name("TT_Duplicate"));
            Assert.Equal("Delete Work.kcal?", english.Of("Kc_DeleteHead", "Work.kcal"));
            Assert.Equal("Monat", new Words("De")["View_Month"]);
            Assert.True(new Words("Ar").IsRightToLeft);
            Assert.False(english.IsRightToLeft);
        }

        // A key that no file has would show up on the screen as the key itself.
        [Fact]
        public void ATextThatIsNowhereIsNoticed()
        {
            var words = new Words("De");
            Assert.Empty(words.Missing);
            Assert.Equal("NoSuchText", words["NoSuchText"]);
            Assert.Equal(["NoSuchText"], words.Missing);
        }

        [Theory]
        [InlineData("de-AT", "De")]
        [InlineData("zh-Hant-HK", "ZhTW")]
        [InlineData("zh-Hans-CN", "ZhCN")]
        [InlineData("pt-PT", "PtBR")]
        [InlineData("nn-NO", "NbNO")]
        [InlineData("fi-FI", "EnUS")]
        public void TheAppStartsInThePhonesLanguage(string culture, string language) =>
            Assert.Equal(language, Words.For(CultureInfo.GetCultureInfo(culture)));
    }
}

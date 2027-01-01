using System;
using System.Globalization;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    // Sentence box: the box reads a typed line into the fields the edit panel opens with.
    public sealed class QuickAddParserTests
    {
        // Wednesday 18 November 2026, 10:15.
        private static readonly DateTime Now = new DateTime(2026, 11, 18, 10, 15, 0);
        private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

        private static QuickAddResult Parse(string text, CultureInfo? culture = null)
            => QuickAdd.Parse(text, Now, culture ?? Us, QuickAddWords.English);

        [Theory]
        [InlineData("999999999999h")]
        [InlineData("999999999999m")]
        [InlineData("337h")]
        [InlineData("20161m")]
        public void ExcessiveDurationStaysEditableWithoutOverflow(string duration)
        {
            var result = Parse("meeting 3pm for " + duration);
            Assert.Equal(TimeSpan.FromHours(1), result.End - result.Start);
            Assert.Contains(duration, result.Title);
        }

        [Theory]
        [InlineData("336h")]
        [InlineData("20160m")]
        public void FourteenDayDurationRemainsAccepted(string duration)
            => Assert.Equal(new DateTime(2026, 12, 2, 15, 0, 0), Parse("meeting 3pm for " + duration).End);

        [Fact]
        public void WeekdayTimeAndPlaceFillEveryField()
        {
            var r = Parse("lunch with Dave fri 12:30 at Mel's");
            Assert.Equal("lunch with Dave", r.Title);
            Assert.Equal(new DateTime(2026, 11, 20, 12, 30, 0), r.Start);
            Assert.Equal(new DateTime(2026, 11, 20, 13, 30, 0), r.End);
            Assert.Equal("Mel's", r.Location);
            Assert.False(r.AllDay);
        }

        [Theory]
        [InlineData("call mom tomorrow 3pm", 2026, 11, 19, 15, 0)]
        [InlineData("call mom today at 4:45pm", 2026, 11, 18, 16, 45)]
        [InlineData("standup noon", 2026, 11, 18, 12, 0)]
        [InlineData("dentist 9am", 2026, 11, 19, 9, 0)]
        [InlineData("dentist nov 30 2pm", 2026, 11, 30, 14, 0)]
        [InlineData("dentist 30 november 14:00", 2026, 11, 30, 14, 0)]
        [InlineData("dentist 12/2 8:15", 2026, 12, 2, 8, 15)]
        [InlineData("dentist 1/5/2027 8:15", 2027, 1, 5, 8, 15)]
        [InlineData("gig wed 21:00", 2026, 11, 18, 21, 0)]
        [InlineData("gig next wed 21:00", 2026, 11, 25, 21, 0)]
        [InlineData("budget review jan 3", 2027, 1, 3, 0, 0)]
        public void DatesAndTimesResolve(string text, int y, int mo, int d, int h, int mi)
            => Assert.Equal(new DateTime(y, mo, d, h, mi, 0), Parse(text).Start);

        // Thailand, Iran and Saudi Arabia count the years differently, and the last two the months too. A year is read in the
        // region's calendar or as an ordinary one, whichever is closer to today.
        [Theory]
        [InlineData("th-TH", "x 15/1/2570", 2027, 1, 15)]
        [InlineData("th-TH", "x 15/1/2027", 2027, 1, 15)]
        [InlineData("th-TH", "x 15/1/70", 2027, 1, 15)]
        [InlineData("th-TH", "x 15/1/27", 2027, 1, 15)]
        [InlineData("th-TH", "x 15/1", 2027, 1, 15)]
        [InlineData("th-TH", "x 2027/01/15", 2027, 1, 15)]
        [InlineData("th-TH", "x 15 มกราคม 2570", 2027, 1, 15)]
        [InlineData("th-TH", "x 15 มกราคม 2027", 2027, 1, 15)]
        [InlineData("th-TH", "x 29/2/2571", 2028, 2, 29)]
        [InlineData("fa-IR", "x 1405/10/25", 2027, 1, 15)]
        [InlineData("fa-IR", "x 10/10", 2026, 12, 31)]
        [InlineData("fa-IR", "x 25 دی 1405", 2027, 1, 15)]
        [InlineData("fa-IR", "x 2027/1/15", 2027, 1, 15)]
        [InlineData("ar-SA", "x 7/8/1448", 2027, 1, 15)]
        [InlineData("ar-SA", "x 7/8/48", 2027, 1, 15)]
        [InlineData("ar-SA", "x 15/1/2027", 2027, 1, 15)]
        [InlineData("en-US", "x 1/15/70", 2070, 1, 15)]
        public void AYearIsReadInTheRegionsCalendarOrAsAnOrdinaryOne(string culture, string text, int y, int mo, int d)
            => Assert.Equal(new DateTime(y, mo, d), Parse(text, CultureInfo.GetCultureInfo(culture)).Start.Date);

        // A Persian keyboard types Persian digits, an Arabic one can type Arabic-Indic digits and a Hindi
        // one can type Devanagari digits. Regex \d matches them, but int.Parse does not read them, so a
        // time typed that way threw.
        [Theory]
        [InlineData("dentist ۱۲:۳۰")]   // Persian 12:30
        [InlineData("dentist ١٢:٣٠")]   // Arabic-Indic 12:30
        [InlineData("dentist १२:३०")]   // Devanagari 12:30
        public void EasternArabicDigitsReadAsATime(string text)
        {
            var r = Parse(text);
            Assert.Equal(new DateTime(2026, 11, 18, 12, 30, 0), r.Start);
            Assert.Equal("dentist", r.Title);
        }

        [Fact]
        public void APastTimeWithNoDateMeansTomorrow()
            => Assert.Equal(new DateTime(2026, 11, 19, 9, 0, 0), Parse("dentist 9am").Start);

        [Theory]
        [InlineData("soundcheck 3-5pm", 15, 17, 0)]
        [InlineData("soundcheck 3pm-5:30pm", 15, 17, 30)]
        [InlineData("soundcheck 15:00-16:15", 15, 16, 15)]
        [InlineData("soundcheck 3pm for 2h", 15, 17, 0)]
        [InlineData("soundcheck 3pm for 90m", 15, 16, 30)]
        [InlineData("soundcheck 3pm for 1.5h", 15, 16, 30)]
        public void RangesAndLengthsSetTheEnd(string text, int startHour, int endHour, int endMinute)
        {
            var r = Parse(text);
            Assert.Equal(new DateTime(2026, 11, 18, startHour, 0, 0), r.Start);
            Assert.Equal(new DateTime(2026, 11, 18, endHour, endMinute, 0), r.End);
            Assert.Equal("soundcheck", r.Title);
        }

        [Fact]
        public void ADateWithNoTimeIsAllDay()
        {
            var r = Parse("mom visiting sat");
            Assert.True(r.AllDay);
            Assert.Equal(new DateTime(2026, 11, 21), r.Start.Date);
            Assert.Equal("mom visiting", r.Title);
        }

        [Fact]
        public void AllDayWordsWin()
        {
            var r = Parse("travel day fri all day");
            Assert.True(r.AllDay);
            Assert.Equal(new DateTime(2026, 11, 20), r.Start.Date);
            Assert.Equal("travel day", r.Title);
        }

        [Fact]
        public void NoDateOrTimeStartsAtTheNextHour()
        {
            var r = Parse("think about setlist");
            Assert.False(r.AllDay);
            Assert.Equal(new DateTime(2026, 11, 18, 11, 0, 0), r.Start);
            Assert.Equal(new DateTime(2026, 11, 18, 12, 0, 0), r.End);
        }

        [Fact]
        public void HashWordsBecomeCategories()
        {
            var r = Parse("rehearsal #band thu 7pm #music");
            Assert.Equal("rehearsal", r.Title);
            Assert.Equal("band, music", r.Categories);
        }

        [Fact]
        public void PlaceStopsAtTheDateAndTime()
        {
            var r = Parse("coffee at Joe's Diner tomorrow 8am");
            Assert.Equal("coffee", r.Title);
            Assert.Equal("Joe's Diner", r.Location);
            Assert.Equal(new DateTime(2026, 11, 19, 8, 0, 0), r.Start);
        }

        [Fact]
        public void WordsThatOnlyLookLikeKeywordsStayInTheTitle()
        {
            var r = Parse("look at the van");
            Assert.Equal("look", r.Title);
            Assert.Equal("the van", r.Location);
            var plain = Parse("format the drive");
            Assert.Equal("format the drive", plain.Title);
            Assert.Equal("", plain.Location);
        }

        [Fact]
        public void DayFirstCulturesReadNumericDatesDayFirst()
        {
            var r = Parse("dentist 2/12 8:15", CultureInfo.GetCultureInfo("en-GB"));
            Assert.Equal(new DateTime(2026, 12, 2, 8, 15, 0), r.Start);
        }

        [Fact]
        public void WeekdayAndMonthNamesComeFromTheCulture()
        {
            var de = CultureInfo.GetCultureInfo("de-DE");
            var r = QuickAdd.Parse("Probe freitag 19:00", Now, de, QuickAddWords.English);
            Assert.Equal(new DateTime(2026, 11, 20, 19, 0, 0), r.Start);
            Assert.Equal("Probe", r.Title);
            var m = QuickAdd.Parse("Probe 3 dezember", Now, de, QuickAddWords.English);
            Assert.Equal(new DateTime(2026, 12, 3), m.Start.Date);
        }

        [Fact]
        public void LocalizedKeywordsAreRead()
        {
            var words = new QuickAddWords(today: "heute", tomorrow: "morgen", next: "nächsten", at: "in",
                forWord: "für", allDay: "ganztägig", noon: "mittag");
            var r = QuickAdd.Parse("Essen morgen 12:30 in Berlin für 2h", Now, CultureInfo.GetCultureInfo("de-DE"), words);
            Assert.Equal("Essen", r.Title);
            Assert.Equal("Berlin", r.Location);
            Assert.Equal(new DateTime(2026, 11, 19, 12, 30, 0), r.Start);
            Assert.Equal(new DateTime(2026, 11, 19, 14, 30, 0), r.End);
        }

        [Theory]
        [InlineData("dinner 7:30 pm", 19, 30)]
        [InlineData("dinner 3 pm", 15, 0)]
        [InlineData("dinner at 7 pm", 19, 0)]
        public void AnAmOrPmWordJoinsTheNumberBeforeIt(string text, int h, int m)
        {
            var r = Parse(text);
            Assert.Equal(new DateTime(2026, 11, 18, h, m, 0), r.Start);
            Assert.Equal("dinner", r.Title);
            Assert.Equal("", r.Location);
        }

        [Fact]
        public void AtABareHourIsATimeNotAPlace()
        {
            var r = Parse("dinner at 7");
            Assert.Equal("", r.Location);
            Assert.Equal(new DateTime(2026, 11, 18, 19, 0, 0), r.Start);
        }

        [Fact]
        public void ARangeEndWithoutAMarkTakesTheStartsMark()
        {
            var r = Parse("meeting 2pm-3");
            Assert.Equal(new DateTime(2026, 11, 18, 14, 0, 0), r.Start);
            Assert.Equal(new DateTime(2026, 11, 18, 15, 0, 0), r.End);
        }

        [Theory]
        [InlineData("read Chapter 1-2")]
        [InlineData("buy 3.5 kg flour")]
        public void PlainNumbersStayInTheTitle(string text)
            => Assert.Equal(text, Parse(text).Title);

        [Fact]
        public void APlaceKeepsWordsThatLookLikeDays()
        {
            var r = Parse("brunch tomorrow 10am at Sun Cafe");
            Assert.Equal("Sun Cafe", r.Location);
            Assert.Equal(new DateTime(2026, 11, 19, 10, 0, 0), r.Start);
        }

        [Fact]
        public void TodaysWeekdayWithAPastTimeMeansNextWeek()
            => Assert.Equal(new DateTime(2026, 11, 25, 9, 0, 0), Parse("standup wed 9am").Start);

        [Fact]
        public void MultiWordKeywordsAreRead()
        {
            var nb = new QuickAddWords("i dag", "i morgen", "neste", "hos", "i", "hele dagen", "kl. 12");
            var r = QuickAdd.Parse("Lunsj i morgen kl. 12 hos Per", Now, CultureInfo.GetCultureInfo("nb-NO"), nb);
            Assert.Equal("Lunsj", r.Title);
            Assert.Equal("Per", r.Location);
            Assert.Equal(new DateTime(2026, 11, 19, 12, 0, 0), r.Start);
        }

        // The example in each language's Quick Add hint reads back the way the English one does, even
        // though "lunch" in Hindi and Indonesian holds that language's noon word.
        [Theory]
        [InlineData("hi-IN", "दोपहर का खाना राहुल के साथ शुक्र 12:30 स्थान मेल्स", "दोपहर का खाना राहुल के साथ", "मेल्स",
            "आज", "कल", "अगले", "स्थान", "अवधि", "पूरा दिन", "दोपहर 12 बजे")]
        [InlineData("id-ID", "makan siang dengan Dave jum 12:30 di Mel's", "makan siang dengan Dave", "Mel's",
            "hari ini", "besok", "depan", "di", "selama", "sepanjang hari", "tengah hari")]
        [InlineData("nl-NL", "lunch met Dave vrijdag 12:30 bij Mel's", "lunch met Dave", "Mel's",
            "vandaag", "morgen", "volgende", "bij", "voor", "hele dag", "middag")]
        [InlineData("th-TH", "กินข้าวกับเดฟ วันศุกร์ 12:30 ที่ ร้านเมล", "กินข้าวกับเดฟ", "ร้านเมล",
            "วันนี้", "พรุ่งนี้", "สัปดาห์หน้า", "ที่", "นาน", "ทั้งวัน", "เที่ยง")]
        public void TheHintsExampleReadsBack(string culture, string text, string title, string place,
            string today, string tomorrow, string next, string at, string forWord, string allDay, string noon)
        {
            var words = new QuickAddWords(today, tomorrow, next, at, forWord, allDay, noon);
            var r = QuickAdd.Parse(text, Now, CultureInfo.GetCultureInfo(culture), words);
            Assert.Equal(title, r.Title);
            Assert.Equal(place, r.Location);
            Assert.Equal(new DateTime(2026, 11, 20, 12, 30, 0), r.Start);
        }

        [Theory]
        [InlineData("hi-IN", "बैठक कल दोपहर 12 बजे", "बैठक", "दोपहर 12 बजे")]
        [InlineData("id-ID", "rapat besok tengah hari", "rapat", "tengah hari")]
        public void TheNoonWordReadsAsNoon(string culture, string text, string title, string noon)
        {
            string tomorrow = culture == "hi-IN" ? "कल" : "besok";
            var words = new QuickAddWords("-", tomorrow, "-", "-", "-", "-", noon);
            var r = QuickAdd.Parse(text, Now, CultureInfo.GetCultureInfo(culture), words);
            Assert.Equal(title, r.Title);
            Assert.Equal(new DateTime(2026, 11, 19, 12, 0, 0), r.Start);
        }

        [Theory]
        [InlineData("party 12/31/9999 11pm for 2h")]
        [InlineData("party 12/31/9999 11pm-1am")]
        [InlineData("party 12/31/9999")]
        public void DatesAtTheEndOfTheCalendarDoNotThrow(string text)
        {
            var r = Parse(text);
            Assert.True(r.End >= r.Start);
        }

        [Fact]
        public void EmptyTextHasNoTitle()
            => Assert.Equal("", Parse("   ").Title);
    }
}

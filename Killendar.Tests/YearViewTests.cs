using System;
using Killendar.Models;
using Killendar.Views;
using Xunit;

namespace Killendar.Tests
{
    // Year view: twelve months, busier days shaded darker, prev and next move a year.
    public sealed class YearViewTests
    {
        private static CalendarEvent Timed(int month, int day, int hour, double hours) => new CalendarEvent
        {
            Title = "x",
            Start = new DateTime(2026, month, day, hour, 0, 0),
            End = new DateTime(2026, month, day, hour, 0, 0).AddHours(hours),
        };

        [Fact]
        public void EachAppointmentOnADayRaisesItsLevel()
        {
            var levels = YearView.BusyLevels(new[] { Timed(3, 4, 9, 1), Timed(3, 4, 13, 1), Timed(3, 5, 9, 1) }, 2026);
            Assert.Equal(2, levels[new DateTime(2026, 3, 4)]);
            Assert.Equal(1, levels[new DateTime(2026, 3, 5)]);
            Assert.False(levels.ContainsKey(new DateTime(2026, 3, 6)));
        }

        [Fact]
        public void LevelsStopAtTheDarkestShade()
        {
            var many = new CalendarEvent[9];
            for (int i = 0; i < many.Length; i++) many[i] = Timed(6, 1, 8 + i, 0.5);
            Assert.Equal(YearView.MaxLevel, YearView.BusyLevels(many, 2026)[new DateTime(2026, 6, 1)]);
        }

        [Fact]
        public void AMultiDayAppointmentShadesEveryDayItTouches()
        {
            var trip = new CalendarEvent { Title = "trip", AllDay = true, Start = new DateTime(2026, 7, 10), End = new DateTime(2026, 7, 13) };
            var levels = YearView.BusyLevels(new[] { trip }, 2026);
            Assert.Equal(1, levels[new DateTime(2026, 7, 10)]);
            Assert.Equal(1, levels[new DateTime(2026, 7, 12)]);
            Assert.False(levels.ContainsKey(new DateTime(2026, 7, 13)));
        }

        [Fact]
        public void AnEveningThatEndsAtMidnightStaysOnItsOwnDay()
        {
            var levels = YearView.BusyLevels(new[] { Timed(9, 9, 22, 2) }, 2026);
            Assert.True(levels.ContainsKey(new DateTime(2026, 9, 9)));
            Assert.False(levels.ContainsKey(new DateTime(2026, 9, 10)));
        }

        [Fact]
        public void DaysOutsideTheYearAreLeftOut()
        {
            var nye = new CalendarEvent { Title = "nye", Start = new DateTime(2026, 12, 31, 22, 0, 0), End = new DateTime(2027, 1, 1, 2, 0, 0) };
            var levels = YearView.BusyLevels(new[] { nye }, 2026);
            Assert.True(levels.ContainsKey(new DateTime(2026, 12, 31)));
            Assert.False(levels.ContainsKey(new DateTime(2027, 1, 1)));
        }

        [Theory]
        [InlineData(2026, 3, 15, 1, 2027, 3, 15)]
        [InlineData(2026, 3, 15, -1, 2025, 3, 15)]
        [InlineData(2028, 2, 29, 1, 2029, 2, 28)]
        public void StepMovesOneYear(int y, int m, int d, int direction, int ey, int em, int ed)
            => Assert.Equal(new DateTime(ey, em, ed), YearView.StepBy(new DateTime(y, m, d), direction));

        // Month shows a Thai year in Thailand, so Year does too. A Persian year begins in March and isn't the same twelve months.
        [Theory]
        [InlineData("en-US", "2026")]
        [InlineData("th-TH", "2569")]
        [InlineData("fa-IR", "2026")]
        public void TheHeadingSaysTheYearThatMonthSays(string culture, string expected)
        {
            var before = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
                Assert.Equal(expected, YearView.YearOf(new DateTime(2026, 12, 31)));
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = before; }
        }

        [Theory]
        [InlineData(9999, 1, 9999)]
        [InlineData(1, -1, 1)]
        public void StepStopsAtTheEdgesOfTheCalendar(int y, int direction, int ey)
            => Assert.Equal(ey, YearView.StepBy(new DateTime(y, 6, 1), direction).Year);

        [Fact]
        public void BusyLevelsWorkInTheLastYear()
        {
            var ev = new CalendarEvent { Title = "x", Start = new DateTime(9999, 12, 31, 9, 0, 0), End = new DateTime(9999, 12, 31, 10, 0, 0) };
            Assert.Equal(1, YearView.BusyLevels(new[] { ev }, 9999)[new DateTime(9999, 12, 31)]);
        }

        [Theory]
        [InlineData(4, 3)]
        [InlineData(3, 4)]
        public void TheGridAlwaysHasRoomForTwelveMonths(int columns, int rows)
            => Assert.Equal(rows, YearView.RowsFor(columns));

        // A month 100 tall has its last week's foot at 90, and the next row's names start 6 into that row.
        [Theory]
        [InlineData(0, 100, 98)]    // a tight window: the rule sits in the 16px between 90 and 106
        [InlineData(0, 160, 128)]   // a tall one: between 90 and 166
        [InlineData(1, 160, 288)]
        public void ARuleSitsHalfwayBetweenTwoRowsOfMonths(int row, double rowHeight, double top)
            => Assert.InRange(YearView.RuleTop(row, rowHeight, 100), top - 1, top);
    }
}

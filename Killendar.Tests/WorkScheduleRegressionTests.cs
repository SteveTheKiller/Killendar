using System;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    // S15: configurable workdays and hours, including weeks that are not Monday to Friday.
    [Collection("Calendar settings")]
    public sealed class WorkScheduleRegressionTests
    {
        [Fact]
        public void DefaultsToMondayToFridayNineToFive()
        {
            WorkSchedule.Load(null, null);
            Assert.True(WorkSchedule.IsWorkday(DayOfWeek.Monday));
            Assert.False(WorkSchedule.IsWorkday(DayOfWeek.Saturday));
            Assert.Equal(9, WorkSchedule.StartHour);
            Assert.Equal(17, WorkSchedule.EndHour);
        }

        [Fact]
        public void SundayToThursdayIsAWholeWorkWeek()
        {
            WorkSchedule.Load("0,1,2,3,4", "8-16");
            try
            {
                var (first, count) = WorkSchedule.WorkWeek(new DateTime(2026, 10, 21), DayOfWeek.Sunday);
                Assert.Equal(new DateTime(2026, 10, 18), first);
                Assert.Equal(5, count);
                Assert.True(WorkSchedule.IsWorkingHour(8));
                Assert.False(WorkSchedule.IsWorkingHour(16));
            }
            finally { WorkSchedule.Load(null, null); }
        }

        [Fact]
        public void GapsInsideTheWeekStayAsShadedColumns()
        {
            WorkSchedule.Load("1,3,5", null);
            try
            {
                var (first, count) = WorkSchedule.WorkWeek(new DateTime(2026, 10, 21), DayOfWeek.Monday);
                Assert.Equal(new DateTime(2026, 10, 19), first);
                Assert.Equal(5, count);   // Monday to Friday, Tuesday and Thursday shaded
                Assert.False(WorkSchedule.IsWorkday(DayOfWeek.Tuesday));
            }
            finally { WorkSchedule.Load(null, null); }
        }

        [Fact]
        public void TheFullDayShowsWhenWorkHoursAreOff()
        {
            WorkSchedule.Load(null, "8-17");
            try { Assert.Equal((0, 24), WorkSchedule.HoursShown(false, [])); }
            finally { WorkSchedule.Load(null, null); }
        }

        [Fact]
        public void WorkHoursTrimTheGridToTheWorkingDay()
        {
            WorkSchedule.Load(null, "8-17");
            try { Assert.Equal((8, 17), WorkSchedule.HoursShown(true, [(9.5, 10.5)])); }
            finally { WorkSchedule.Load(null, null); }
        }

        [Fact]
        public void AnAppointmentOutsideWorkHoursWidensTheGridInsteadOfHiding()
        {
            WorkSchedule.Load(null, "8-17");
            try
            {
                // 6:30 to 7:15 pulls the top up to 6; 18:20 to 19:00 pushes the bottom to 19.
                Assert.Equal((6, 19), WorkSchedule.HoursShown(true, [(6.5, 7.25), (18 + 1 / 3.0, 19)]));
                // An appointment running to midnight keeps the last hour.
                Assert.Equal((8, 24), WorkSchedule.HoursShown(true, [(22, 24)]));
            }
            finally { WorkSchedule.Load(null, null); }
        }

        [Theory]
        [InlineData("en-US", "8-17", "8-5")]
        [InlineData("de-DE", "8-17", "8-17")]
        [InlineData("en-US", "0-12", "12-12")]
        public void TheToggleNamesTheWorkHoursOnTheCultureClock(string culture, string hours, string label)
        {
            WorkSchedule.Load(null, hours);
            try { Assert.Equal(label, WorkSchedule.RangeLabel(new System.Globalization.CultureInfo(culture))); }
            finally { WorkSchedule.Load(null, null); }
        }

        [Theory]
        [InlineData("", "")]
        [InlineData("9,x", "17-9")]
        [InlineData("garbage", "25-30")]
        public void UnreadableSettingsKeepTheDefault(string days, string hours)
        {
            WorkSchedule.Load(days, hours);
            Assert.Equal(5, WorkSchedule.Days.Count);
            Assert.Equal(9, WorkSchedule.StartHour);
        }

        [Fact]
        public void SettingsRoundTrip()
        {
            Assert.Equal("0,2,4", WorkSchedule.FormatDays([DayOfWeek.Thursday, DayOfWeek.Sunday, DayOfWeek.Tuesday]));
            Assert.Equal("7-15", WorkSchedule.FormatHours(7, 15));
        }
    }
}

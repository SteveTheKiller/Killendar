using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Killendar.Models;
using Killendar.Services;
using TimeZoneConverter;
using Xunit;

namespace Killendar.Tests
{
    [Collection("Calendar settings")]
    public class RecurrenceExpansionBoundsTests
    {
        [Fact]
        public void ZonedCountedSeriesFromYearOneExpandsQuickly()
        {
            WithStored(Wrap("DTSTART;TZID=America/New_York:00010102T090000\r\nDURATION:PT1H\r\nRRULE:FREQ=DAILY;COUNT=2147483647\r\n"), store =>
            {
                store.GetInRange(new DateTime(2026, 7, 1), new DateTime(2026, 7, 8));
                var watch = Stopwatch.StartNew();
                var week = store.GetInRange(new DateTime(2026, 7, 1), new DateTime(2026, 7, 8));
                watch.Stop();
                Assert.Equal(7, week.Count);
                Assert.True(watch.ElapsedMilliseconds < 250, "One week took " + watch.ElapsedMilliseconds + " ms.");
            });
        }

        [Fact]
        public void CountSkipsEverySpringForwardGapBeforeTheVisibleRange()
        {
            // 02:30 does not exist in New York on 2020-03-08, 2021-03-14 and 2022-03-13, so
            // the 1000th valid occurrence lands three days after the 1000th pattern day.
            WithStored(Wrap("DTSTART;TZID=America/New_York:20200101T023000\r\nDURATION:PT30M\r\nRRULE:FREQ=DAILY;COUNT=1000\r\n"), store =>
            {
                var zone = TZConvert.GetTimeZoneInfo("America/New_York");
                var tail = store.GetInRange(new DateTime(2022, 9, 20), new DateTime(2022, 10, 5))
                    .Select(e => TimeZoneInfo.ConvertTimeFromUtc(e.Start.ToUniversalTime(), zone)).ToArray();
                Assert.Equal(new DateTime(2022, 9, 29, 2, 30, 0), tail.Last());
                Assert.Contains(new DateTime(2022, 9, 28, 2, 30, 0), tail);
            });
        }

        private static string Wrap(string properties) => "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:expansion-bounds-series\r\n" + properties + "END:VEVENT\r\nEND:VCALENDAR\r\n";

        private static void WithStored(string text, Action<EventStore> verify)
        {
            string root = Path.Combine(TestScratch.Root + @"\recurrence-bounds", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var store = new EventStore();
            try
            {
                store.Open(Path.Combine(root, "calendar.kcal"));
                Assert.Equal(1, store.ImportEvents(IcsService.ParseText(text).Events));
                verify(store);
            }
            finally
            {
                store.Close();
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }
    }
}

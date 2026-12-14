using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    // Opening and writing calendar files as every host does it, without a window.
    [Collection("Calendar settings")]
    public sealed class CalendarTransferTests
    {
        // Each text is its own key and first value, so a test sees what was said and how often.
        private static string Loc(string key) => "[" + key + " {0}]";

        private static string Save(string name, string text)
        {
            string folder = Directory.CreateDirectory(Path.Combine(TestScratch.Root, Guid.NewGuid().ToString("N"))).FullName;
            string path = Path.Combine(folder, name);
            File.WriteAllText(path, text, new UTF8Encoding(false));
            return path;
        }

        private static string Invite(string uid, string title, int sequence = 0, string more = "") =>
            "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nUID:" + uid + "\r\nSEQUENCE:" + sequence + "\r\nDTSTAMP:2026100" + (sequence + 1) + "T090000Z\r\nSUMMARY:" + title +
            "\r\nDTSTART:20261022T090000\r\nDTEND:20261022T100000\r\n" + more + "END:VEVENT\r\nEND:VCALENDAR\r\n";

        private static ImportPlan Take(EventStore store, CalendarImport import)
        {
            var plan = import.Plan(store);
            if (plan.HasWork) { store.WriteImport(plan, CancellationToken.None); store.PublishImport(plan); }
            return plan;
        }

        [Theory]
        [InlineData(".ics")]
        [InlineData(".ICS")]
        [InlineData(".vcs")]
        public void AFileThatIsNothingElseIsReadAsACalendar(string extension)
        {
            using var fixture = new AppointmentFixture();
            var import = CalendarImport.Read(Save("a" + extension, Invite("a@example.com", "Dentist")), extension, CancellationToken.None);

            var plan = Take(fixture.Store, import);

            Assert.Equal("Dentist", Assert.Single(fixture.Store.Events).Title);
            Assert.False(import.Asks(plan));
            Assert.Equal("[Str_Status_Imported 1]", import.Summary(plan, Loc));
        }

        [Fact]
        public void AnInviteInsideAnEmailIsFoundAndAnEmailWithoutOneIsRefused()
        {
            using var fixture = new AppointmentFixture();
            string mail = "From: a@example.com\r\nMIME-Version: 1.0\r\nContent-Type: text/calendar; charset=utf-8\r\n\r\n" + Invite("b@example.com", "Meeting");

            Take(fixture.Store, CalendarImport.Read(Save("b.eml", mail), ".eml", CancellationToken.None));

            Assert.Equal("Meeting", Assert.Single(fixture.Store.Events).Title);
            Assert.Equal("Str_Status_NoInvite", CalendarImport.Read(Save("c.eml", "From: a@example.com\r\n\r\nHello"), ".eml", CancellationToken.None).Refusal);
        }

        [Fact]
        public void ASpreadsheetIsTakenOnceAndOneWithOtherColumnsIsRefused()
        {
            using var fixture = new AppointmentFixture();
            string path = Save("d.csv", CsvService.BuildCsv([new CalendarEvent { Title = "Lunch", Start = new(2026, 10, 2, 12, 0, 0), End = new(2026, 10, 2, 13, 0, 0) }]));

            Take(fixture.Store, CalendarImport.Read(path, ".csv", CancellationToken.None));
            var again = CalendarImport.Read(path, ".csv", CancellationToken.None);
            var plan = Take(fixture.Store, again);

            Assert.Single(fixture.Store.Events);
            Assert.Equal(1, plan.AlreadyPresent);
            Assert.Equal("[Str_Status_ImportedSkipped 0]", again.Summary(plan, Loc));
            Assert.False(again.Asks(plan));   // nothing would be added, so there is nothing to agree to
            Assert.Equal("Str_Status_CsvBadHeader", CalendarImport.Read(Save("e.csv", "Color,Size\r\nred,1\r\n"), ".csv", CancellationToken.None).Refusal);
        }

        [Fact]
        public void ANewerInviteAsksBeforeItChangesWhatIsHere()
        {
            using var fixture = new AppointmentFixture();
            Take(fixture.Store, CalendarImport.Read(Save("f.ics", Invite("f@example.com", "Old")), ".ics", CancellationToken.None));
            var import = CalendarImport.Read(Save("f.ics", Invite("f@example.com", "New", 1)), ".ics", CancellationToken.None);

            var plan = import.Plan(fixture.Store);

            Assert.True(import.Asks(plan));
            Assert.Equal("[Str_Imp_PreviewChanges 0]", import.Question(plan, Loc));
            Assert.Equal("[Str_Imp_PvNewer 1]", import.Details(plan, Loc));
            Assert.Equal("[Str_Status_Imported 0][Str_Status_ImportNewer 1]", import.Summary(plan, Loc));
            Assert.Equal("Old", Assert.Single(fixture.Store.Events).Title);
        }

        [Fact]
        public void WhatCannotBeKeptIsSaidBeforeAndAfter()
        {
            using var fixture = new AppointmentFixture();
            string text = Invite("g@example.com", "Kept").Replace("END:VCALENDAR", "BEGIN:VTODO\r\nUID:t@example.com\r\nSUMMARY:Task\r\nEND:VTODO\r\nEND:VCALENDAR");
            var import = CalendarImport.Read(Save("g.ics", text), ".ics", CancellationToken.None);

            var plan = import.Plan(fixture.Store);

            Assert.True(import.Asks(plan));
            Assert.Equal("[Str_Imp_PreviewHead 1]", import.Question(plan, Loc));
            Assert.Equal("[Str_Imp_PvSkipped 1]", import.Details(plan, Loc));
            Assert.Equal("[Str_Status_Imported 1][Str_Status_ImportUnsupported 1]", import.Summary(plan, Loc));
        }

        [Fact]
        public void AFailureIsSaidAndOneThatIsTooLargeNamesTheLimits()
        {
            Assert.Equal("[Str_Status_ImportFailed gone]", CalendarImport.Failure(new IOException("gone"), Loc));
            Assert.Equal("[Str_Status_ImportTooLarge 50]", CalendarImport.Failure(new ImportLimitException("large"), Loc));
        }

        private static CalendarEvent Daily(int count) => new()
        {
            Title = "Pills", Start = new(2026, 10, 5, 8, 0, 0), End = new(2026, 10, 5, 8, 30, 0), Repeat = RepeatFreq.Daily, RepeatCount = count,
        };

        [Fact]
        public void ACalendarFileKeepsTheRepeatAndTheOthersGetEveryDate()
        {
#if NETFRAMEWORK   // Killendar.Engine.Tests runs this on modern .NET too, which has no themes to load.
            System.IO.Packaging.PackUriHelper.Create(new Uri("file:///calendar.html"));   // registers pack: before any theme code
#endif
            using var fixture = new AppointmentFixture();
            fixture.Store.Add(Daily(3));
            var export = new CalendarExport(fixture.Store);
            string ics = Save("h.ics", ""), csv = Save("h.csv", ""), html = Save("h.html", "");

            var calendar = export.Prepare(".ics", default, default, whole: true);
            var sheet = export.Prepare(".csv", default, default, whole: true);
            var page = export.Prepare(".html", default, default, whole: true);
            Assert.Equal(0, calendar.Write(ics, new HtmlOptions()));
            sheet.Write(csv, new HtmlOptions());
            page.Write(html, new HtmlOptions());

            Assert.Equal((1, 3, 3), (calendar.Rows.Count, sheet.Rows.Count, page.Rows.Count));
            Assert.Contains("RRULE:FREQ=DAILY", File.ReadAllText(ics));
            Assert.Equal(3, CsvService.ParseFile(csv).Events.Count);
            Assert.Contains("Pills", File.ReadAllText(html));
            Assert.All([calendar, sheet, page], one => Assert.Null(one.EndlessUntil));
        }

        [Fact]
        public void ARangeTakesOnlyWhatIsInIt()
        {
            using var fixture = new AppointmentFixture();
            fixture.Store.Add(Daily(10));
            fixture.Store.Add(new CalendarEvent { Title = "Later", Start = new(2026, 11, 2, 9, 0, 0), End = new(2026, 11, 2, 10, 0, 0) });
            var export = new CalendarExport(fixture.Store);

            Assert.Equal("Pills", Assert.Single(export.Prepare(".ics", new(2026, 10, 6), new(2026, 10, 8), whole: false).Rows).Title);
            Assert.Equal(2, export.Prepare(".csv", new(2026, 10, 6), new(2026, 10, 8), whole: false).Rows.Count);
        }

        [Fact]
        public void ARepeatWithoutEndNamesTheDayTheFileStopsAt()
        {
            using var fixture = new AppointmentFixture();
            var start = DateTime.Today.AddYears(1).AddHours(9);
            fixture.Store.Add(new CalendarEvent { Title = "Forever", Start = start, End = start.AddHours(1), Repeat = RepeatFreq.Weekly });
            var export = new CalendarExport(fixture.Store);

            Assert.Equal(start.Date.AddYears(1), export.Prepare(".csv", default, default, whole: true).EndlessUntil);
            Assert.Null(export.Prepare(".ics", default, default, whole: true).EndlessUntil);   // it has the rule itself
            Assert.Null(export.Prepare(".csv", start.Date, start.Date.AddDays(1), whole: false).EndlessUntil);
        }

        [Fact]
        public void ASpreadsheetWithAFormulaInItSaysSo()
        {
            using var fixture = new AppointmentFixture();
            fixture.Store.Add(new CalendarEvent { Title = "=1+1", Start = new(2026, 10, 2, 9, 0, 0), End = new(2026, 10, 2, 10, 0, 0) });
            var export = new CalendarExport(fixture.Store);

            Assert.True(export.Prepare(".csv", default, default, whole: true).MarksFormulas);
            Assert.False(export.Prepare(".html", default, default, whole: true).MarksFormulas);
        }
    }
}

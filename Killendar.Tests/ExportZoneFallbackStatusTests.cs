using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    // IE-001: a repeat whose time zone cannot be written is exported on UTC's clock instead of
    // failing the export, and the status line says how many were.
    public sealed class ExportZoneFallbackStatusTests
    {
        [Fact]
        public void AnExportWithoutFallbacksReportsOnlyTheCount()
        {
            var host = new EnglishCalendarHost();
            Assert.Equal("Appointments exported: 12", CalendarExport.Done(host.Loc, 12, 0));
        }

        [Fact]
        public void FallbacksToUtcAreSaid()
        {
            var host = new EnglishCalendarHost();
            Assert.Equal("Appointments exported: 12. Repeating appointments written in UTC because their time zone could not be exported: 2",
                CalendarExport.Done(host.Loc, 12, 2));
        }
    }
}

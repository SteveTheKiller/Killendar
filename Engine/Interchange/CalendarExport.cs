using System;
using System.Collections.Generic;
using System.Linq;
using Killendar.Models;

namespace Killendar.Services
{
    /// <summary>Which appointments an export carries, and the writing of them, for every format that
    /// goes out: .ics, .csv and a web page. The format is the file's ending.</summary>
    internal sealed class CalendarExport(EventStore store, Func<string, string>? loc = null)
    {
        private const int WholeExportOccurrenceLimit = 50000;

        /// <summary>An export that is ready to be written, with what the user should know first.</summary>
        internal sealed class Ready
        {
            internal string Format = "";
            internal List<CalendarEvent> Rows = [];
            internal DateTime From, ToExclusive;

            /// <summary>A repeat that never ends is in here only up to this day. Null when nothing is cut off.</summary>
            internal DateTime? EndlessUntil;

            /// <summary>Text that a spreadsheet would take for a formula gets an apostrophe in front.</summary>
            internal bool MarksFormulas;

            /// <summary>Writes the file. Returns how many repeats went out on UTC's clock because their
            /// time zone could not be written.</summary>
            internal int Write(string path, HtmlOptions page)
            {
                switch (Format)
                {
                    case ".csv": CsvService.ExportToFile(Rows, path); return 0;
                    case ".htm":
                    case ".html": HtmlExport.ExportToFile(Rows, From, ToExclusive, path, page); return 0;
                    default: return IcsService.ExportToFile(Rows, path);
                }
            }
        }

        /// <summary>Gathers [from, toEx), or everything there is.</summary>
        internal Ready Prepare(string format, DateTime from, DateTime toEx, bool whole)
        {
            format = format.ToLowerInvariant();
            // .ics keeps series as RULES, not expanded rows - that is the format's whole
            // point, and the receiving calendar rebuilds the dates itself.
            if (format is not (".csv" or ".htm" or ".html"))
                return new Ready { Format = format, Rows = whole ? [.. store.Events] : SelectForIcs(from, toEx), From = from, ToExclusive = toEx };

            // CSV and HTML get EXPANDED occurrences - one row or chip per date, which is
            // what a spreadsheet reader or a printed month expects. GetInRange does the
            // expansion, so overrides and skipped dates behave exactly as on screen.
            DateTime? endless = null;
            if (whole)
            {
                WholeCalendarSpan(out from, out toEx);
                if (store.Events.Any(e => e.IsSeries && e.RepeatCount <= 0 && !e.RepeatUntil.HasValue))
                    endless = toEx == DateTime.MaxValue ? toEx.Date : toEx.AddDays(-1).Date;
            }
            var rows = GatherRangeRows(from, toEx);
            return new Ready
            {
                Format = format, Rows = rows, From = from, ToExclusive = toEx, EndlessUntil = endless,
                MarksFormulas = format == ".csv" && CsvService.RequiresSpreadsheetProtection(rows),
            };
        }

        /// <summary>The status after an export. Repeats whose time zone could not be written went
        /// out on UTC's clock rather than failing the export, and the user is told how many.</summary>
        internal static string Done(Func<string, string> loc, int count, int zoneFallbacks)
        {
            string status = string.Format(loc("Str_Status_Exported"), count);
            return zoneFallbacks == 0 ? status : status + string.Format(loc("Str_Status_ExportZoneUtc"), zoneFallbacks);
        }

        /// <summary>The name an export is offered under: a Gregorian date whatever the region's calendar.</summary>
        internal static string SuggestedName(DateTime today, string extension = ".ics") => FormattableString.Invariant($"killendar-{today:yyyy-MM-dd}{extension}");

        /// <summary>
        /// Which STORED rows a ranged .ics export carries. A series is included WHOLE when any of
        /// its occurrences falls in the range - clipping an RRULE to a window means rewriting the
        /// rule, and a rewritten rule that disagrees with the original is worse than a file that
        /// carries a few dates beyond the window. A series travels with all its overrides, even
        /// ones outside the range: an override is part of the series' truth, and dropping it
        /// resurrects the date it replaced.
        /// </summary>
        internal List<CalendarEvent> SelectForIcs(DateTime from, DateTime toEx)
        {
            var masters = new HashSet<Guid>();
            foreach (var e in store.Events)
                if (e.IsSeries && Recurrence.Expand(e, from, toEx).Any())
                    masters.Add(e.Id);
                else if (e.IsOverride && e.Start < toEx && e.End > from)
                    masters.Add(e.SeriesKey);

            var result = new List<CalendarEvent>();
            foreach (var e in store.Events)
            {
                if (e.IsSeries)       { if (masters.Contains(e.Id)) result.Add(e); }
                else if (e.IsOverride) { if (masters.Contains(e.SeriesKey) ||
                                             (e.Start < toEx && e.End > from)) result.Add(e); }
                else                  { if (e.Start < toEx && e.End > from) result.Add(e); }
            }
            return result;
        }

        /// <summary>
        /// The span "whole calendar" means for the formats that need real dates (CSV, HTML).
        /// First appointment to last, where "last" for a series is its final occurrence - worked
        /// out exactly for a count- or date-limited series. A never-ending series contributes
        /// at least its first year, and its chosen export range is confirmed before publication.
        /// </summary>
        internal void WholeCalendarSpan(out DateTime from, out DateTime toEx)
        {
            var today = DateTime.Today;
            from = today;
            var last  = today;

            foreach (var e in store.Events)
            {
                if (e.Start.Date < from) from = e.Start.Date;

                if (!e.IsSeries)
                {
                    if (e.End.Date > last) last = e.End.Date;
                    continue;
                }

                if (e.RepeatCount <= 0 && !e.RepeatUntil.HasValue)
                {
                    var anchor = e.Start.Date > today ? e.Start.Date : today;
                    var cap = anchor.Year == 9999 ? DateTime.MaxValue.Date : anchor.AddYears(1);
                    if (cap > last) last = cap;
                    continue;
                }

                int count = 0;
                foreach (var occ in Recurrence.Expand(e, e.Start, DateTime.MaxValue))
                {
                    if (++count > WholeExportOccurrenceLimit) RequireExportRange();
                    if (occ.End.Date > last) last = occ.End.Date;
                }
            }

            toEx = last == DateTime.MaxValue.Date ? DateTime.MaxValue : last.AddDays(1);
            // The combined span can extend another series beyond its individual horizon.
            // Bound the total work before GetInRange materializes the flattened export.
            CheckCount(from, toEx);
        }

        /// <summary>
        /// The expanded rows a CSV or HTML export of [from, toEx) carries. The same occurrence
        /// ceiling as the whole-calendar path applies, counted lazily so an endless series over a
        /// century stops at the limit instead of materializing every date.
        /// </summary>
        internal List<CalendarEvent> GatherRangeRows(DateTime from, DateTime toEx)
        {
            CheckCount(from, toEx);
            return store.GetInRange(from, toEx);
        }

        private void CheckCount(DateTime from, DateTime toEx)
        {
            int total = 0;
            foreach (var e in store.Events.Where(e => e.IsSeries))
                foreach (var _ in Recurrence.Expand(e, from, toEx))
                    if (++total > WholeExportOccurrenceLimit) RequireExportRange();
        }

        private void RequireExportRange()
            => throw new InvalidOperationException(string.Format(
                loc?.Invoke("Str_Exp_RangeRequired") ?? "Whole calendar export supports up to {0} recurring appointments. Choose a date range.",
                WholeExportOccurrenceLimit.ToString("N0")));
    }
}

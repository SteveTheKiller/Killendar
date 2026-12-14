using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Killendar.Models;

namespace Killendar.Services
{
    /// <summary>
    /// What a calendar file yielded, whichever format it was, and what is said about taking it in:
    /// the question before, when something would be changed or lost, and the sentence after. The host
    /// owns the waiting and the asking. Its lookup for Str_ texts is handed in.
    /// </summary>
    internal sealed class CalendarImport
    {
        private List<CalendarEvent> _events = [], _canceledEvents = [], _canceledOccurrences = [];
        private bool _csv;
        private int _repeating, _unreadable, _malformed, _unsupported, _unsupportedRanges, _canceled, _lostDetails, _zoneApproximated;

        private CalendarImport() { }

        /// <summary>The text that says why the file is none Killendar reads, or null.</summary>
        internal string? Refusal { get; private set; }

        /// <summary>Reads a file by its ending. Never touches a store, so it can run on a worker
        /// thread while the calendar changes in the meantime.</summary>
        internal static CalendarImport Read(string path, string extension, CancellationToken cancel)
        {
            switch (extension.ToLowerInvariant())
            {
                case ".csv":
                {
                    var parsed = CsvService.ParseFile(path, cancel);
                    // Not the Outlook column set: refused whole, with the expected columns named.
                    // Guessing at arbitrary columns means guessing what "Date" means and getting
                    // it wrong, which corrupts quietly - worse than a clear no.
                    if (!parsed.HeaderValid) return new CalendarImport { Refusal = "Str_Status_CsvBadHeader" };
                    return new CalendarImport
                    {
                        _events = parsed.Events,
                        _csv = true,
                        _unreadable = parsed.Unreadable,
                        _malformed = parsed.Malformed,
                    };
                }
                case ".eml":
                {
                    string? ics = EmlService.ExtractCalendarText(path);
                    if (ics == null) return new CalendarImport { Refusal = "Str_Status_NoInvite" };
                    return From(IcsService.ParseText(ics, cancel));
                }
                default:
                    return From(IcsService.ParseFile(path, cancel));
            }
        }

        private static CalendarImport From(IcsParseResult parsed) => new()
        {
            _events = parsed.Events,
            _repeating = parsed.Repeating,
            _unreadable = parsed.Unreadable,
            _unsupported = parsed.Unsupported,
            _unsupportedRanges = parsed.UnsupportedRanges,
            _canceled = parsed.Canceled,
            _lostDetails = parsed.LostDetails,
            _zoneApproximated = parsed.ZoneApproximated,
            _canceledEvents = parsed.CanceledEvents,
            _canceledOccurrences = parsed.CanceledOccurrences,
        };

        /// <summary>Compares the file with the calendar as it is now. Writes nothing.</summary>
        internal ImportPlan Plan(EventStore store)
        {
            var events = _csv ? CsvService.Importable(store, _events) : _events;
            var plan = store.PlanImport(events, _canceledEvents, _canceledOccurrences);
            plan.AlreadyPresent += _events.Count - events.Count;
            return plan;
        }

        /// <summary>Changing or removing appointments already here always asks first, and so does
        /// anything the user would not get back by importing this file.</summary>
        internal bool Asks(ImportPlan plan) => plan.ChangesExisting || (plan.Fresh.Count > 0 &&
            plan.AlreadyPresent + _repeating + _unreadable + _malformed + _unsupported + _canceled + _lostDetails + _zoneApproximated > 0);

        internal string Question(ImportPlan plan, Func<string, string> loc) => plan.ChangesExisting
            ? string.Format(loc("Str_Imp_PreviewChanges"), plan.Fresh.Count, plan.NewerInvites, plan.Cancellations)
            : string.Format(loc("Str_Imp_PreviewHead"), plan.Fresh.Count);

        /// <summary>What the question is about, one line each.</summary>
        internal string Details(ImportPlan plan, Func<string, string> loc)
        {
            var lines = new List<string>();
            void Line(int count, string key)
            {
                if (count > 0) lines.Add(string.Format(loc(key), count));
            }
            Line(plan.NewerInvites, "Str_Imp_PvNewer");
            Line(plan.Cancellations, "Str_Imp_PvCancelsHere");
            Line(plan.AlreadyPresent, "Str_Imp_PvDuplicates");
            Line(_canceled - plan.Cancellations, "Str_Imp_PvCanceled");
            Line(_lostDetails, "Str_Imp_PvLost");
            Line(_repeating, "Str_Imp_PvRepeat");
            Line(_zoneApproximated, "Str_Imp_PvZone");
            Line(_unreadable + _malformed + _unsupported, "Str_Imp_PvSkipped");
            return string.Join("\n", lines);
        }

        /// <summary>What was done, for the plan that was written.</summary>
        internal string Summary(ImportPlan plan, Func<string, string> loc)
        {
            int added = plan.Fresh.Count;
            var status = new StringBuilder(plan.AlreadyPresent > 0
                ? string.Format(loc("Str_Status_ImportedSkipped"), added, plan.AlreadyPresent)
                : string.Format(loc("Str_Status_Imported"), added));

            // No separator is added here: each locale's string carries its OWN leading punctuation,
            // because the sentence break is "." in Latin scripts, "。" in Japanese and Chinese and
            // "।" in Bengali. Hardcoding ". " would put a Western full stop in every language.
            void Note(int count, string key)
            {
                if (count > 0) status.Append(string.Format(loc(key), count));
            }
            // Everything the file contained that Killendar could not keep is SAID, not
            // swallowed. A repeat rule too exotic to draw in particular imports as a single
            // date, and the user has no way of discovering that except by missing the second
            // occurrence.
            Note(plan.NewerInvites, "Str_Status_ImportNewer");
            Note(plan.Cancellations, "Str_Status_ImportCancelsHere");
            Note(_repeating, "Str_Status_ImportRepeat");
            Note(_zoneApproximated, "Str_Status_ImportZone");
            Note(_unreadable, "Str_Status_ImportUnreadable");
            Note(_malformed, "Str_Status_ImportMalformed");
            Note(_unsupported - _unsupportedRanges, "Str_Status_ImportUnsupported");
            Note(_unsupportedRanges, "Str_Status_ImportUnsupportedRanges");
            Note(_canceled - plan.Cancellations, "Str_Status_ImportCanceled");
            Note(_lostDetails, "Str_Status_ImportLostDetails");
            // The safety backup before the write is best effort, and a failed one is said.
            if (plan.BackupError != null) status.Append(" " + string.Format(loc("Str_Status_BackupFailed"), plan.BackupError));
            return status.ToString();
        }

        internal static string Failure(Exception problem, Func<string, string> loc) => problem is ImportLimitException
            ? string.Format(loc("Str_Status_ImportTooLarge"), ImportLimits.MaxBytes / (1024 * 1024), ImportLimits.MaxEvents)
            : string.Format(loc("Str_Status_ImportFailed"), problem.Message);
    }
}

using System.Globalization;
using Killendar.Models;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>How much of a series an edit or a deletion is for.</summary>
    internal enum Reach { ThisDate, Following, Series }

    internal enum RepeatEnd { Never, After, On }

    /// <summary>
    /// An appointment while it is edited, and how it gets into the file. The rules are those of the Windows
    /// app's AppointmentEditor, which reads them out of its text boxes. Whatever the phone does not show
    /// stays in the appointment as it was.
    /// </summary>
    internal sealed class Draft
    {
        private readonly EventStore _store;
        private readonly CalendarEvent? _original;
        private readonly string _before, _attendeesBefore;
        private readonly bool _freeBefore;
        private DateTime _start, _end;
        private DateTime? _nominalEnd;
        private bool _allDay;
        private RepeatFreq _repeat;

        private Draft(EventStore store, CalendarEvent? original, DateTime start)
        {
            (_store, _original) = (store, original);
            if (original == null)
            {
                _start = start.Ticks > DateTime.MaxValue.Ticks - TimeSpan.TicksPerHour ? DateTime.MaxValue.Date.AddHours(22) : start;
                _end = _start.AddHours(1);
                Reminder = Reminders.ParseDefault(Settings.Get(Reminders.DefaultSetting));
            }
            else
            {
                (Title, Location, Description, Categories, Reminder) = (original.Title, original.Location, original.Description, original.Categories, original.ReminderMinutes);
                Attendees = string.Join(", ", original.Attendees);
                IsFree = MeetingInfo.IsFree(original);
                _allDay = original.AllDay;
                _start = original.Start;
                // The file has the midnight after the last day. A person is asked for the last day.
                _end = _allDay ? CalendarDateSpan.VisibleAllDayEnd(original.Start, original.End) : original.End;
                if (!_allDay && NominalDuration.HasValue(original)) _nominalEnd = original.End;
                var master = original.IsOccurrence ? store.GetSeriesMaster(original) : null;
                IsOneOfMany = master != null;
                CanFollow = IsOneOfMany && store.CanSplit(original);
                var pattern = master ?? original;
                (_repeat, Every, MonthWeek, Shift) = (pattern.Repeat, Math.Max(1, pattern.RepeatInterval), pattern.RepeatMonthWeek, pattern.RepeatShift);
                Days = [.. pattern.RepeatDays];
                Extra = [.. pattern.ExtraDates];
                (Ends, Count, Until) = pattern.RepeatCount > 0 ? (RepeatEnd.After, pattern.RepeatCount, (DateTime?)null)
                    : pattern.RepeatUntil is { } until ? (RepeatEnd.On, 0, until.Date) : (RepeatEnd.Never, 0, null);
            }
            (_attendeesBefore, _freeBefore) = (Attendees, IsFree);
            _before = State();
        }

        internal static Draft New(EventStore store, DateTime start) => new(store, null, start);
        internal static Draft Of(EventStore store, CalendarEvent one) => new(store, one.Clone(), one.Start);

        internal bool IsNew => _original == null;

        /// <summary>The appointment as it is in the file, or null for a new one.</summary>
        internal CalendarEvent? Original => _original;

        /// <summary>Who was invited and who answered, if it came as an invitation.</summary>
        internal MeetingInfo? Meeting => _original == null ? null : MeetingInfo.From(_original);

        /// <summary>One date of a series, so it has to be said how far a change reaches.</summary>
        internal bool IsOneOfMany { get; }

        /// <summary>The series can be cut at this date.</summary>
        internal bool CanFollow { get; }

        internal Reach Reach { get; set; }

        /// <summary>The pattern is the series' own, so a single date has none to change.</summary>
        internal bool HasPattern => !IsOneOfMany || Reach != Reach.ThisDate;

        internal string Title { get; set; } = "";
        internal string Location { get; set; } = "";
        internal string Description { get; set; } = "";
        internal string Attendees { get; set; } = "";
        internal string Categories { get; set; } = "";
        internal int? Reminder { get; set; }
        internal bool IsFree { get; set; }

        // ---- When ----

        internal bool AllDay
        {
            get => _allDay;
            set
            {
                if (value == _allDay) return;
                (_allDay, _nominalEnd) = (value, null);
                // One that was all day has no time of its own yet.
                if (!value && _start.TimeOfDay == default && _end.TimeOfDay == default) (_start, _end) = (_start.AddHours(9), _end.AddHours(10));
            }
        }

        /// <summary>The end moves along, so the appointment keeps its length.</summary>
        internal DateTime Start
        {
            get => _start;
            set
            {
                var now = AsItWas(value, _original?.Start);
                long moved = Minute(now).Ticks - Minute(_start).Ticks;
                if (moved == 0) return;
                bool isLength = !_allDay && _nominalEnd is { } nominal && Minute(_end) == Minute(nominal);
                try
                {
                    if (isLength) _end = (_nominalEnd = NominalDuration.EndAfterStartChange(_original!, now)).Value;
                    else (_end, _nominalEnd) = (AsItWas(Minute(_end).AddTicks(moved), _original?.End), null);
                }
                catch (ArgumentOutOfRangeException) { return; }
                _start = now;
                if (_repeat == RepeatFreq.Monthly && !MonthWeeks().Contains(MonthWeek)) MonthWeek = Recurrence.FitMonthWeek(_start, MonthWeek);
            }
        }

        /// <summary>The end, or the last day of one that is all day.</summary>
        internal DateTime End { get => _end; set => _end = AsItWas(value, _original?.End); }

        private static DateTime Minute(DateTime time) => new(time.Ticks - time.Ticks % TimeSpan.TicksPerMinute);

        // Only minutes can be chosen. The seconds of a time that is the same as before stay, and so does
        // which of the two it is when the clock was set back.
        private DateTime AsItWas(DateTime chosen, DateTime? original) =>
            original is { } was && !_original!.AllDay && !_allDay && Minute(chosen) == Minute(was) ? was : DateTime.SpecifyKind(chosen, DateTimeKind.Unspecified);

        // ---- Repeats ----

        internal RepeatFreq Repeat
        {
            get => _repeat;
            set
            {
                if (value == _repeat) return;
                _repeat = value;
                if (!MonthWeeks().Contains(MonthWeek)) MonthWeek = 0;
            }
        }

        internal int Every { get; set; } = 1;
        internal int MonthWeek { get; set; }

        /// <summary>On a day off it stays (0), or moves to the next workday (1) or the one before (-1).</summary>
        internal int Shift { get; set; }
        internal List<DateTime> Extra { get; } = [];
        private List<DayOfWeek> Days { get; } = [];
        internal RepeatEnd Ends { get; set; }
        internal int Count { get; set; }
        internal DateTime? Until { get; set; }

        /// <summary>Without any day of its own, a weekly one is on the weekday it starts on.</summary>
        internal bool IsOn(DayOfWeek day) => Days.Count == 0 ? day == _start.DayOfWeek : Days.Contains(day);

        internal void Toggle(DayOfWeek day)
        {
            if (Days.Count == 0) Days.Add(_start.DayOfWeek);
            if (!Days.Remove(day)) Days.Add(day);
            Days.Sort();
        }

        internal void SetDays(IEnumerable<DayOfWeek> days)
        {
            Days.Clear();
            Days.AddRange(days.Order());
        }

        /// <summary>What a monthly one can go by: the date (0), the first to fourth such weekday, or the last (-1).</summary>
        internal IReadOnlyList<int> MonthWeeks()
        {
            int week = Recurrence.WeekOfMonth(_start);
            return [0, .. week <= 4 ? [week] : Array.Empty<int>(), .. Recurrence.IsLastWeekdayOfMonth(_start) ? [-1] : Array.Empty<int>()];
        }

        // ---- Categories ----

        internal bool Has(string category) => EventStore.SplitCategories(Categories).Contains(category, StringComparer.OrdinalIgnoreCase);

        /// <summary>In the order they were chosen, because the first one gives the color.</summary>
        internal void Toggle(string category)
        {
            var all = EventStore.SplitCategories(Categories);
            if (all.RemoveAll(c => string.Equals(c, category, StringComparison.OrdinalIgnoreCase)) == 0) all.Add(category);
            Categories = string.Join(", ", all);
        }

        // ---- Into the file ----

        /// <summary>There is something here that is not in the file.</summary>
        internal bool HasChanges => State() != _before;

        private string State() => string.Join('\u0001', Title, Location, Description, Attendees, Categories, Reminder, IsFree, _allDay,
            _start.Ticks, _end.Ticks, _repeat, Every, string.Join(',', Days), MonthWeek, Shift, string.Join(',', Extra.Select(d => d.Ticks)), Ends, Count, Until?.Ticks);

        /// <summary>The appointment as it was saved last, for what the app says about it.</summary>
        internal CalendarEvent? Saved { get; private set; }

        /// <summary>Null when it is in the file. Otherwise the name of the text that says what is wrong, or
        /// what the file's own error was.</summary>
        internal string? Save()
        {
            string title = Title.Trim();
            if (title.Length == 0) return "Err_NoTitle";
            var (start, end) = (_start, _end);
            if (_allDay)
            {
                if (start.Date == DateTime.MaxValue.Date || end.Date == DateTime.MaxValue.Date) return "Err_DateRange";
                if (end.Date < start.Date) return "Err_EndBeforeStart";
                (start, end) = (start.Date, CalendarDateSpan.ExclusiveAllDayEnd(start, end));
            }
            else if (end.ToUniversalTime() <= start.ToUniversalTime()) return "Err_EndBeforeStart";
            if (HasPattern && _repeat != RepeatFreq.None)
            {
                if (Every < 1) return "Err_RepeatInterval";
                if (Ends == RepeatEnd.After && Count < 1 || Ends == RepeatEnd.On && (Until is not { } until || until < FirstDate())) return "Err_RepeatEnd";
            }

            // A copy, so that a file that cannot be written leaves the draft and its original alone.
            var one = _original?.Clone() ?? new CalendarEvent();
            bool isLength = !_allDay && _nominalEnd is { } nominal && Minute(_end) == Minute(nominal);
            if (!isLength) (one.DurationDays, one.DurationTimeTicks) = (0, 0);
            (one.Title, one.Start, one.End, one.AllDay) = (title, start, end, _allDay);
            (one.Location, one.Description) = (Location.Trim(), Description.Trim());
            (one.Categories, one.ReminderMinutes) = (EventStore.NormalizeCategories(Categories), Reminder);
            if (Attendees != _attendeesBefore) one.Attendees = [.. Attendees.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
            if (IsFree != _freeBefore) MeetingInfo.SetFree(one, IsFree);
            if (_original != null)
            {
                IcsService.DropStaleKeptProperties(one, _original.Description, _original.AllDay);
                IcsService.DropStaleAlarms(one, _original.ReminderMinutes);
            }
            if (HasPattern) ApplyPattern(one);

            if (IsNew) _store.Add(one);
            else if (!IsOneOfMany) _store.Update(one);
            else if (Reach == Reach.Series) _store.UpdateSeries(one);
            else if (Reach == Reach.Following) _store.UpdateFollowing(one);
            else _store.SaveOccurrence(one);
            if (_store.LoadError == null) Saved = one;
            return _store.LoadError;
        }

        // The first date there would be. A whole series starts earlier than the date that is edited.
        private DateTime FirstDate() =>
            IsOneOfMany && Reach == Reach.Series && _store.GetSeriesMaster(_original!) is { } master ? master.Start.Date : _start.Date;

        private void ApplyPattern(CalendarEvent one)
        {
            one.Repeat = _repeat;
            if (_repeat == RepeatFreq.None)
            {
                // Nothing of the old pattern stays, or a repeat set later would skip its dates.
                (one.RepeatInterval, one.RepeatMonthWeek, one.RepeatShift, one.RepeatCount, one.RepeatUntil) = (1, 0, 0, 0, null);
                (one.RepeatDays, one.ExtraDates, one.SkipDates) = ([], [], []);
                return;
            }
            one.RepeatInterval = Every;
            one.RepeatDays = _repeat == RepeatFreq.Weekly ? [.. Days] : [];
            one.RepeatMonthWeek = _repeat == RepeatFreq.Monthly ? MonthWeek : 0;
            one.ExtraDates = [.. Extra.Select(d => d.Date).Distinct()];
            one.RepeatShift = Shift;
            one.RepeatCount = Ends == RepeatEnd.After ? Count : 0;
            one.RepeatUntil = Ends == RepeatEnd.On ? Until : null;
        }

        /// <summary>Takes it out of the file, as far as was chosen. Null, or what the file's error was.</summary>
        internal string? Delete()
        {
            if (_original == null) return null;
            if (IsOneOfMany && Reach == Reach.Series) _store.DeleteSeries(_store.GetSeriesMaster(_original)!.Id);
            else if (IsOneOfMany && Reach == Reach.Following) _store.DeleteFollowing(_original);
            else if (IsOneOfMany) _store.DeleteOccurrence(_original);
            else if (_original.IsSeries) _store.DeleteSeries(_original.Id);
            else _store.Delete(_original.Id);
            return _store.LoadError;
        }
    }
}

using System;
using System.Globalization;
using System.Linq;
using Killendar.Controls;
using Killendar.Models;
using Killendar.Services;

namespace Killendar.Features
{
    /// <summary>
    /// Creating and editing an appointment. There is deliberately no dialog window: the panel is
    /// the editor.
    ///
    /// Dates and times are typed, not picked. A styled DatePicker is a lot of template for
    /// something a keyboard user types faster anyway, and the stock one ignores the theme. The
    /// pattern comes from DateFormatManager so the hint, the display and the parse can never
    /// disagree.
    /// </summary>
    internal sealed class AppointmentEditor
    {
        private readonly IAppointmentView _view;
        private readonly EventStore _store;

        /// <summary>The appointment being edited, or null when composing a new one.</summary>
        private CalendarEvent? _editing;

        private bool _allDay;

        /// <summary>The start the end boxes were last aligned to. When the start moves, the end
        /// moves by the same amount so the appointment keeps its length (#14). Null until the
        /// panel has finished loading, so filling the boxes never counts as an edit.</summary>
        private DateTime? _followedStart;
        private bool _loading;
        private CultureInfo _timeCulture = CultureInfo.CurrentCulture;
        private DateTime? _nominalEnd;

        internal AppointmentEditor(IAppointmentView view, EventStore store)
        {
            _view = view;
            _store = store;
        }

        /// <summary>True while an existing appointment is loaded, so the shell knows a delete is
        /// meaningful.</summary>
        internal bool IsEditingExisting => _editing != null;

        /// <summary>Forgets the loaded appointment. Called when the panel closes, which is how
        /// Cancel, Esc and the panel chevron discard on purpose.</summary>
        internal void Clear() { _nominalEnd = null; _baseline = null; Edit(null); }

        // ---- while something arrives from another device ----

        /// <summary>Something waited because of <see cref="IsBusyWith"/>, and doesn't have to anymore.</summary>
        internal Action? EditEnded { get; set; }
        private bool _madeWait, _asking;

        private void Edit(CalendarEvent? ev) { _editing = ev; LetIn(); }
        private void LetIn() { if (!_madeWait) return; _madeWait = false; EditEnded?.Invoke(); }

        /// <summary>Asked before a change from another device is shown: whether somebody has typed something into this
        /// appointment, or is being asked about it. Then the change waits, and what they save doesn't write over it.</summary>
        internal bool IsBusyWith(Guid row)
        {
            if (_editing == null || (_editing.Id != row && _editing.SeriesKey != row)) return false;
            return (_asking || HasUnsavedChanges) && (_madeWait = true);
        }

        /// <summary>The calendar has changed, and it came from another device. A panel that nobody has typed into shows what's true
        /// now, or closes if the appointment is gone. Saving it as it was would undo the change.</summary>
        internal void Arrived()
        {
            if (_editing is not { } shown || _asking || HasUnsavedChanges) return;
            if (Current(shown) is not { } now)
            {
                Clear();
                _view.ClosePanel();
                if (_store.GetById(shown.SeriesKey) == null) _view.SetStatus(string.Format(_view.Loc("Str_Status_Deleted"), shown.Title));
                return;
            }
            // Something else has changed. Filling the boxes again would move the caret.
            if (now.Id == shown.Id && now.Modified == shown.Modified && now.Categories == shown.Categories) return;
            Fill(now);
            Show();
        }

        /// <summary>The appointment as it is in the calendar now. One date of a series is known by its original date, because it gets
        /// a row of its own, or loses it, when somebody changes only that date.</summary>
        private CalendarEvent? Current(CalendarEvent shown)
        {
            // A date without a row has its series' number.
            if (shown.Id != shown.SeriesId && _store.GetById(shown.Id) is { } row) return row;
            if (shown.OccurrenceStart is not { } original) return null;
            var date = original.Date;
            bool IsIt(CalendarEvent e) => e.SeriesKey == shown.SeriesKey && (e.OccurrenceStart ?? e.Start).Date == date;
            // A date can be shown some days from where the pattern puts it.
            var week = TimeSpan.FromDays(7);
            var from = date - DateTime.MinValue > week ? date - week : DateTime.MinValue;
            var to = DateTime.MaxValue - date > week ? date + week : DateTime.MaxValue;
            return _store.Events.FirstOrDefault(e => e.IsOverride && IsIt(e)) ?? _store.GetInRange(from, to, e => e.SeriesKey == shown.SeriesKey).FirstOrDefault(IsIt);
        }

        /// <summary>The panel's contents as they were right after it opened. Null while the panel
        /// is not composing or editing anything.</summary>
        private string? _baseline;

        /// <summary>True when the panel holds input that differs from what it opened with.</summary>
        internal bool HasUnsavedChanges => _baseline != null && Snapshot() != _baseline;

        /// <summary>
        /// Called before anything replaces the panel's contents: a new appointment, another one,
        /// a day's agenda, another Killendar, or quitting. True when there is nothing to lose or the
        /// user chose to discard it; false means leave everything as it is.
        /// </summary>
        internal bool ConfirmReplace()
        {
            if (!HasUnsavedChanges) return true;
            switch (_view.AskAboutDraft())
            {
                case DraftChoice.Save:
                    // A save that is refused (a bad date, a failed write) leaves the panel open
                    // with its error, so nothing replaces it.
                    Save();
                    return !HasUnsavedChanges;
                case DraftChoice.Discard:
                    // Closed as after Save, because not everything that asks goes on to refill the panel.
                    Clear();
                    _view.ClosePanel();
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Every value the panel would save, as one comparable string.</summary>
        private string Snapshot() => string.Join("\u0001",
            _view.FieldTitle, _view.FieldLocation, _view.FieldDescription, _view.FieldAttendees,
            _view.FieldCategories, _view.FieldReminder, _view.FieldShowAsFree, _view.FieldStartDate, _view.FieldStartTime, _view.FieldEndDate,
            _view.FieldEndTime, _allDay, _view.FieldRepeat, _view.FieldRepeatEveryN,
            string.Join(",", _view.FieldRepeatDays ?? []), _view.FieldRepeatMonthWeek,
            string.Join(",", (_view.FieldRepeatExtraDates ?? []).Select(d => d.Ticks)), _view.FieldRepeatShift, _view.FieldRepeatCount,
            _view.FieldRepeatUntil?.Ticks, _view.EditWholeSeries, _view.EditFollowing, _view.FieldZoneId);

        /// <summary>The zone the time boxes are on, or null for this computer's clock.</summary>
        private TimeZoneInfo? FieldZone => _allDay || !TimeZones.Show ? null : TimeZones.Find(_view.FieldZoneId);

        /// <summary>The zone the appointment had when it was opened ("" for a new one).</summary>
        private string _loadedZone = "";

        /// <summary>Opens the panel on a new appointment at <paramref name="when"/>. False when the
        /// user chose to keep editing a draft instead.</summary>
        internal bool NewAt(DateTime when)
        {
            if (!ConfirmReplace()) return false;
            if (when.Ticks > DateTime.MaxValue.Ticks - TimeSpan.TicksPerHour)
            {
                var message = _view.Loc("Str_Err_DateRange");
                _view.ShowError(message);
                _view.SetStatus(message);
                return false;
            }
            _loading = true;
            _timeCulture = CultureInfo.CurrentCulture;
            Edit(null);
            _nominalEnd = null;
            _allDay = false;

            _view.Heading = _view.Loc("Str_Side_New");
            _view.CanDelete = false;

            _view.FieldTitle = "";
            _view.FieldLocation = "";
            _view.FieldDescription = "";
            _view.FieldAttendees = "";
            _view.FieldCategories = "";
            _view.FieldReminder = Reminders.ParseDefault(Settings.Get(Reminders.DefaultSetting));
            _view.FieldShowAsFree = false;
            _view.ShowMeeting(null);

            _view.ResetRepeat();
            _view.RepeatSectionVisible = true;
            _view.SeriesScopeVisible = false;

            var end = when.AddHours(1);
            _loadedZone = "";
            _view.FieldZoneId = "";
            _view.ShowZone(TimeZones.Show, true);
            _view.FieldStartDate = DateFormatManager.Format(when);
            _view.FieldStartTime = FormatTime(when);
            _view.FieldEndDate = DateFormatManager.Format(end);
            _view.FieldEndTime = FormatTime(end);

            Show();
            _view.Focus(AppointmentField.Title);
            return true;
        }

        /// <summary>Opens <paramref name="ev"/> in the panel. False when it was not loaded: another
        /// Killendar's read-only appointment, or the draft question answered Keep editing. A caller
        /// that acts on the loaded appointment next (the card's Duplicate and Delete) checks this,
        /// so it never acts on the draft that stayed.</summary>
        internal bool Load(CalendarEvent ev)
        {
            // Another Killendar shown alongside is read only; changing it means opening it.
            if (ev.SourceCalendar.Length > 0)
            {
                _view.SetStatus(string.Format(_view.Loc("Str_Status_OtherCalendar"), ev.SourceCalendar));
                return false;
            }
            if (!ConfirmReplace()) return false;
            Fill(ev);
            Show();
            _view.Focus(AppointmentField.Title, selectAll: true);
            return true;
        }

        /// <summary>Everything the panel shows of <paramref name="ev"/>. <see cref="Show"/> has to come after it.</summary>
        private void Fill(CalendarEvent ev)
        {
            // Edit a copy: canceling must not leave half-typed changes on the stored object.
            _loading = true;
            _timeCulture = CultureInfo.CurrentCulture;
            Edit(ev.Clone());
            _nominalEnd = !ev.AllDay && NominalDuration.HasValue(ev) ? ev.End : (DateTime?)null;
            _allDay = ev.AllDay;

            _view.Heading = _view.Loc("Str_Side_Edit");
            _view.CanDelete = true;

            _view.FieldTitle = ev.Title;
            _view.FieldLocation = ev.Location;
            _view.FieldDescription = ev.Description;
            _view.FieldAttendees = string.Join(", ", ev.Attendees);
            _view.FieldCategories = ev.Categories;
            _view.FieldReminder = ev.ReminderMinutes;
            _view.FieldShowAsFree = MeetingInfo.IsFree(ev);
            _view.ShowMeeting(MeetingInfo.From(ev));

            // Which of the three kinds of appointment this is decides what the panel offers.
            //   - a plain one: the pattern controls, no scope question;
            //   - one date OF a series: the scope chips, and the pattern belongs to the series so
            //     it is shown only once "the whole series" is chosen (LoadRepeatFrom does that);
            //   - a series master opened directly: the pattern controls, no scope question.
            _view.ResetRepeat();

            var master = ev.IsOccurrence ? _store.GetSeriesMaster(ev) : null;
            bool oneDateOfASeries = master != null;

            _view.SeriesScopeVisible = oneDateOfASeries;
            _view.FollowingOffered = oneDateOfASeries && _store.CanSplit(ev);
            _view.EditWholeSeries = false;
            _view.EditFollowing = false;

            LoadRepeatFrom(master ?? ev);
            // After the pattern is loaded: each repeat field the load writes rebuilds the rows,
            // and a series pattern would bring them back under "This date".
            _view.RepeatSectionVisible = !oneDateOfASeries;

            _loadedZone = TimeZones.ZoneOf(master ?? ev);
            _view.FieldZoneId = _loadedZone;
            _view.ShowZone(TimeZones.Show, !oneDateOfASeries && !ev.IsSeries);
            ShowTimes(ev);
        }

        /// <summary>
        /// A drag on the calendar moved <paramref name="before"/> to <paramref name="after"/>.
        /// When that is the appointment open here, the panel's copy and its time boxes take the
        /// new times, so a Save afterwards keeps the drag instead of putting the old times back.
        /// Time boxes the user already changed are left as typed.
        /// </summary>
        internal void Moved(CalendarEvent before, CalendarEvent after)
        {
            if (_editing == null || _editing.Id != before.Id || _editing.Start != before.Start) return;
            bool clean = !HasUnsavedChanges;
            var typed = (_view.FieldStartDate, _view.FieldStartTime, _view.FieldEndDate, _view.FieldEndTime);
            var old = _editing.Clone();
            _editing.Start = after.Start;
            _editing.End = after.End;
            if (after.OccurrenceStart.HasValue) _editing.OccurrenceStart = after.OccurrenceStart;
            if (_nominalEnd.HasValue) _nominalEnd = after.End;
            _loading = true;
            try
            {
                // The boxes follow the drag only while they still show the times that were loaded.
                ShowTimes(old);
                bool untouched = typed == (_view.FieldStartDate, _view.FieldStartTime, _view.FieldEndDate, _view.FieldEndTime);
                if (untouched) ShowTimes(_editing);
                else (_view.FieldStartDate, _view.FieldStartTime, _view.FieldEndDate, _view.FieldEndTime) = typed;
            }
            finally { _loading = false; }
            _followedStart = CurrentStart();
            SyncHighlightedSelection();
            if (clean) _baseline = Snapshot();
        }

        /// <summary>Writes the start and end boxes for <paramref name="ev"/> on the loaded zone's clock.</summary>
        private void ShowTimes(CalendarEvent ev)
        {
            var zone = TimeZones.Show && !ev.AllDay ? TimeZones.Find(_loadedZone) : null;
            var shownStart = zone == null ? ev.Start : TimeZones.ToZone(ev.Start, zone);
            var shownEnd = zone == null ? ev.End : TimeZones.ToZone(ev.End, zone);

            _view.FieldStartDate = DateFormatManager.Format(shownStart);
            _view.FieldStartTime = FormatTime(shownStart);
            // The model keeps all-day ranges half-open (the stored end is the midnight after the
            // last covered day), while the editor asks for the last day the user can see. Showing
            // the stored boundary here made every edit-save cycle extend the event by one day.
            var displayedEnd = ev.AllDay
                ? CalendarDateSpan.VisibleAllDayEnd(ev.Start, ev.End)
                : shownEnd;
            _view.FieldEndDate = DateFormatManager.Format(displayedEnd);
            _view.FieldEndTime = FormatTime(shownEnd);
        }

        private void Show()
        {
            _view.ClearError();
            _view.DateHint = DateFormatManager.Hint;
            ApplyAllDay();
            _view.OpenPanel();
            SyncHighlightedSelection();
            _loading = false;
            _followedStart = CurrentStart();
            _baseline = Snapshot();
        }

        /// <summary>
        /// Points the calendar's marker at whatever the START boxes currently say. Called when the
        /// panel opens and on every edit of either box, so correcting the date or the time moves
        /// the marker.
        ///
        /// An unparseable half-typed value clears its half rather than leaving the last value that
        /// happened to parse - a stale marker is worse than none. An all-day appointment reports no
        /// time at all, so the day stays marked and no time band is drawn.
        /// </summary>
        internal void SyncHighlightedSelection()
        {
            DateTime? day = TryParseDate(_view.FieldStartDate, out var d) ? d : (DateTime?)null;
            TimeSpan? time = null;
            if (!_allDay && TryParseTime(_view.FieldStartTime, out var t)) time = t;
            if (day.HasValue && time.HasValue && FieldZone is TimeZoneInfo zone)
            {
                var local = TimeZones.FromZone(day.Value.Date + time.Value, zone);
                day = local.Date;
                time = local.TimeOfDay;
            }
            _view.HighlightSelection(day, time);
        }

        /// <summary>Either start box was edited. Wired to TextChanged by the shell.</summary>
        internal void StartEdited()
        {
            SyncHighlightedSelection();
            FollowStart();
        }

        /// <summary>The instant the start boxes describe, or null while one of them is unreadable
        /// (mid-edit, or blank). All-day reads the date alone.</summary>
        private DateTime? CurrentStart()
        {
            if (!TryParseDate(_view.FieldStartDate, out var d)) return null;
            if (_allDay) return d.Date;
            return TryParseTime(_view.FieldStartTime, out var t) ? d.Date + t : (DateTime?)null;
        }

        /// <summary>
        /// Moves the end by however far the start just moved, so a 9 to 10 that is retyped as 8
        /// becomes 8 to 9 rather than 8 to 10 (#14). Runs on every keystroke, so it works from the
        /// last start that was readable: "8", then "8:3", then "8:30" apply three small shifts that
        /// add up to the one the user meant. Nothing happens while the start is half-typed, and an
        /// unreadable end is left alone rather than guessed at.
        /// </summary>
        private void FollowStart()
        {
            if (_loading) return;
            var now = CurrentStart();
            if (now == null) return;
            var was = _followedStart;
            if (was == null || was == now) { _followedStart = now; return; }
            bool readableEnd = TryParseDate(_view.FieldEndDate, out _) &&
                               (_allDay || TryParseTime(_view.FieldEndTime, out _));
            if (_nominalEnd.HasValue && _editing != null && !_allDay)
            {
                if (NominalDuration.HasValue(_editing) &&
                    TryParseDate(_view.FieldEndDate, out var nominalEndDate) &&
                    TryParseTime(_view.FieldEndTime, out var nominalEndTime) &&
                    MatchesDisplayedInstant(nominalEndDate.Date + nominalEndTime,
                        FieldZone is TimeZoneInfo endZone ? TimeZones.ToZone(_nominalEnd.Value, endZone) : _nominalEnd.Value))
                {
                    DateTime movedEnd;
                    try
                    {
                        var movedStart = FieldZone is TimeZoneInfo startZone
                            ? MatchesDisplayedInstant(now.Value, TimeZones.ToZone(_editing.Start, startZone))
                                ? _editing.Start : TimeZones.FromZone(now.Value, startZone)
                            : PreserveDisplayedInstant(now.Value, _editing.Start);
                        movedEnd = NominalDuration.EndAfterStartChange(_editing, movedStart);
                    }
                    catch (ArgumentOutOfRangeException) { return; }
                    catch (OverflowException) { return; }
                    _followedStart = now;
                    _nominalEnd = movedEnd;
                    var shownEnd = FieldZone is TimeZoneInfo displayZone ? TimeZones.ToZone(movedEnd, displayZone) : movedEnd;
                    _view.FieldEndDate = DateFormatManager.Format(shownEnd);
                    _view.FieldEndTime = FormatTime(shownEnd);
                    return;
                }
                _nominalEnd = null;
            }
            if (!TryFollowStart(was.Value, now.Value, _allDay, _view.FieldEndDate, _view.FieldEndTime,
                                out var endDate, out var endTime))
            {
                if (!readableEnd) _followedStart = now;
                return;
            }
            _followedStart = now;
            _view.FieldEndDate = endDate;
            _view.FieldEndTime = endTime;
        }

        /// <summary>The arithmetic behind FollowStart, kept free of the view so it can be tested.
        /// False when the end boxes cannot be read, in which case they are left as they are.</summary>
        internal static bool TryFollowStart(DateTime was, DateTime now, bool allDay,
                                            string endDateText, string endTimeText,
                                            out string endDate, out string endTime)
        {
            endDate = endDateText;
            endTime = endTimeText;
            if (!TryParseDate(endDateText, out var d)) return false;

            if (allDay)
            {
                // The time boxes are hidden; only whole days move, and the time text is kept for
                // when all-day is toggled back off.
                long ticks = d.Date.Ticks + (now.Date.Ticks - was.Date.Ticks);
                if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks) return false;
                endDate = DateFormatManager.Format(new DateTime(ticks));
                return true;
            }

            if (!TryParseTime(endTimeText, out var t)) return false;
            long movedTicks = d.Date.Ticks + t.Ticks + (now.Ticks - was.Ticks);
            if (movedTicks < DateTime.MinValue.Ticks || movedTicks > DateTime.MaxValue.Ticks) return false;
            var moved = new DateTime(movedTicks);
            endDate = DateFormatManager.Format(moved);
            endTime = FormatTime(moved);
            return true;
        }

        internal void ToggleAllDay()
        {
            _nominalEnd = null;
            _allDay = !_allDay;
            ApplyAllDay();
            // All-day has no slot, so the time band has to go (and come back on un-toggling).
            SyncHighlightedSelection();
            // The start now means something different (a day, or a day and a time), so the next
            // edit must measure from the new meaning, not shift the end by a whole time of day.
            _followedStart = CurrentStart();
        }

        internal static CalendarEvent[] RepeatPreview(CalendarEvent probe)
        {
            probe = probe.Clone();
            long available = DateTime.MaxValue.Ticks - probe.Start.Ticks;
            if (available == 0) return [];
            probe.End = probe.Start.AddTicks(Math.Min(TimeSpan.TicksPerHour, available));
            var limit = probe.Start.Year > 9996 ? DateTime.MaxValue : probe.Start.AddYears(3);
            return Recurrence.Expand(probe, probe.Start, limit).Take(4).ToArray();
        }

        /// <summary>All-day hides the time fields rather than disabling them: a grayed-out box you
        /// cannot use is just clutter once the dates carry the whole meaning.</summary>
        private void ApplyAllDay()
            => _view.SetAllDay(_view.Loc(_allDay ? "Str_Chk_AllDayOn" : "Str_Chk_AllDayOff"),
                               timesVisible: !_allDay);

        /// <summary>The clock changed: show the time boxes in it. Like a date style change, this
        /// is not an edit, so a panel with nothing unsaved stays that way.</summary>
        internal void ChangeTimeStyle(TimeStyle style)
        {
            bool clean = !HasUnsavedChanges;
            bool haveStart = TryParseTime(_view.FieldStartTime, out var start);
            bool haveEnd = TryParseTime(_view.FieldEndTime, out var end);
            bool loading = _loading;
            _loading = true;
            try
            {
                DateFormatManager.ApplyTime(style);
                if (haveStart) _view.FieldStartTime = FormatTime(DateTime.Today + start);
                if (haveEnd) _view.FieldEndTime = FormatTime(DateTime.Today + end);
            }
            finally { _loading = loading; }
            _followedStart = CurrentStart();
            Rebaseline(clean);
        }

        /// <summary>Reformatting rewrites the field text; that only counts as an edit if there was
        /// one already.</summary>
        private void Rebaseline(bool clean)
        {
            if (clean && _baseline != null) _baseline = Snapshot();
        }

        /// <summary>After a date-format change: re-render the dates already typed so the panel does
        /// not show a mix of the old pattern and the new one, and update the hint with them.</summary>
        internal void ChangeDateStyle(DateStyle style)
        {
            bool clean = !HasUnsavedChanges;
            bool haveStart = TryParseDate(_view.FieldStartDate, out var start);
            bool haveEnd = TryParseDate(_view.FieldEndDate, out var end);
            var until = _view.FieldRepeatUntil;
            bool loading = _loading;
            _loading = true;
            try
            {
                DateFormatManager.Apply(style);
                if (haveStart) _view.FieldStartDate = DateFormatManager.Format(start);
                if (haveEnd) _view.FieldEndDate = DateFormatManager.Format(end);
                if (until.HasValue) _view.FieldRepeatUntil = until;
                _view.DateHint = DateFormatManager.Hint;
            }
            finally { _loading = loading; }
            _followedStart = CurrentStart();
            Rebaseline(clean);
        }

        /// <summary>After a language change: re-render the panel's own strings.</summary>
        internal void RefreshLocalizedText()
        {
            bool clean = !HasUnsavedChanges;
            // The locale has already changed, but the open fields still use the previous
            // culture's date pattern and separators. Capture them before reformatting.
            var culture = CultureInfo.CurrentCulture;
            bool haveStartDate, haveEndDate;
            DateTime startDate, endDate;
            DateTime? until;
            try
            {
                CultureInfo.CurrentCulture = _timeCulture;
                haveStartDate = TryParseDate(_view.FieldStartDate, out startDate);
                haveEndDate = TryParseDate(_view.FieldEndDate, out endDate);
                until = _view.FieldRepeatUntil;
            }
            finally { CultureInfo.CurrentCulture = culture; }
            bool loading = _loading;
            _loading = true;
            try
            {
                if (haveStartDate) _view.FieldStartDate = DateFormatManager.Format(startDate);
                if (haveEndDate) _view.FieldEndDate = DateFormatManager.Format(endDate);
                if (until.HasValue) _view.FieldRepeatUntil = until;
                _view.DateHint = DateFormatManager.Hint;
                if (TryParseTime(_view.FieldStartTime, _timeCulture, out var start))
                    _view.FieldStartTime = FormatTime(DateTime.Today + start);
                if (TryParseTime(_view.FieldEndTime, _timeCulture, out var end))
                    _view.FieldEndTime = FormatTime(DateTime.Today + end);
                _timeCulture = CultureInfo.CurrentCulture;
            }
            finally { _loading = loading; }
            _followedStart = CurrentStart();
            _view.Heading = _view.Loc(_editing == null ? "Str_Side_New" : "Str_Side_Edit");
            ApplyAllDay();
            Rebaseline(clean);
        }

        /// <summary>
        /// Validates what is on the panel and writes it to the store. Leaves the panel open with an
        /// error and the caret in the offending field when anything does not parse.
        /// </summary>
        internal void Save()
        {
            _view.ClearError();

            var title = _view.FieldTitle.Trim();
            if (title.Length == 0)
            {
                Reject("Str_Err_NoTitle", AppointmentField.Title);
                return;
            }

            if (!TryParseDate(_view.FieldStartDate, out var startDate))
            {
                RejectWithHint("Str_Err_StartDate", AppointmentField.StartDate);
                return;
            }
            if (!TryParseDate(_view.FieldEndDate, out var endDate))
            {
                RejectWithHint("Str_Err_EndDate", AppointmentField.EndDate);
                return;
            }

            DateTime start, end;
            bool preserveNominalDuration = false;
            if (_allDay)
            {
                start = startDate.Date;
                if (endDate.Date == DateTime.MaxValue.Date || startDate.Date == DateTime.MaxValue.Date)
                {
                    Reject("Str_Err_DateRange", AppointmentField.EndDate);
                    return;
                }
                // Refused like the timed path rather than clamped to one day: a typo in the
                // through box must not save something other than what was typed. The time boxes
                // are hidden here, so the caret goes to the end date.
                if (endDate.Date < startDate.Date)
                {
                    Reject("Str_Err_EndBeforeStart", AppointmentField.EndDate);
                    return;
                }
                // All-day is stored half-open, so a one-day event ends at the next midnight.
                end = CalendarDateSpan.ExclusiveAllDayEnd(startDate, endDate);
            }
            else
            {
                if (!TryParseTime(_view.FieldStartTime, out var startTime))
                {
                    Reject("Str_Err_StartTime", AppointmentField.StartTime);
                    return;
                }
                if (!TryParseTime(_view.FieldEndTime, out var endTime))
                {
                    Reject("Str_Err_EndTime", AppointmentField.EndTime);
                    return;
                }
                start = startDate.Date + startTime;
                end = endDate.Date + endTime;
                if (FieldZone is TimeZoneInfo zone)
                {
                    preserveNominalDuration = _editing != null && !_editing.AllDay && _nominalEnd.HasValue &&
                        MatchesDisplayedInstant(end, TimeZones.ToZone(_nominalEnd.Value, zone));
                    // Typed on that zone's clock. Its own rules settle a doubled or skipped time.
                    start = _editing != null && !_editing.AllDay &&
                        MatchesDisplayedInstant(start, TimeZones.ToZone(_editing.Start, zone))
                        ? _editing.Start : TimeZones.FromZone(start, zone);
                    end = _editing != null && !_editing.AllDay &&
                        MatchesDisplayedInstant(end, TimeZones.ToZone(_editing.End, zone))
                        ? _editing.End : TimeZones.FromZone(end, zone);
                    if (preserveNominalDuration) end = _nominalEnd!.Value;
                }
                else
                {
                    preserveNominalDuration = _editing != null && !_editing.AllDay &&
                        _nominalEnd.HasValue && MatchesDisplayedInstant(end, _nominalEnd.Value);
                    if (_editing != null && !_editing.AllDay)
                    {
                        start = PreserveDisplayedInstant(start, _editing.Start);
                        end = preserveNominalDuration ? _nominalEnd!.Value : PreserveDisplayedInstant(end, _editing.End);
                    }
                }

                if (end.ToUniversalTime() <= start.ToUniversalTime())
                {
                    Reject("Str_Err_EndBeforeStart", AppointmentField.EndTime);
                    return;
                }
            }

            var attendees = _view.FieldAttendees
                .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries)
                .Select(a => a.Trim())
                .Where(a => a.Length > 0)
                .ToList();

            // "Ends after N times" or "ends on a date" with nothing readable in the box would fall
            // through as "repeats forever", which is the one surprise this must never spring.
            bool appliesPattern = _editing == null || !_editing.IsOccurrence || _view.EditWholeSeries || _view.EditFollowing;
            if (appliesPattern && _view.FieldRepeat != RepeatFreq.None && _view.FieldRepeatEveryN < 1)
            {
                Reject("Str_Err_RepeatInterval", AppointmentField.RepeatInterval);
                return;
            }
            if (_view.RepeatEndIncomplete)
            {
                Reject("Str_Err_RepeatEnd", AppointmentField.Title);
                return;
            }

            if (_editing == null)
            {
                var ev = new CalendarEvent
                {
                    Title       = title,
                    Start       = start,
                    End         = end,
                    AllDay      = _allDay,
                    Location    = _view.FieldLocation.Trim(),
                    Description = _view.FieldDescription.Trim(),
                    Attendees   = attendees,
                    Categories  = EventStore.NormalizeCategories(_view.FieldCategories),
                    ReminderMinutes = _view.FieldReminder,
                };
                MeetingInfo.SetFree(ev, _view.FieldShowAsFree);
                ApplyRepeatFromPanel(ev);
                if (TimeZones.Show) TimeZones.Apply(ev, _view.FieldZoneId);
                _store.Add(ev);
                if (_store.LoadError != null) { _view.ShowError(_store.LoadError); return; }
                _view.SetStatus(WithOverlaps(string.Format(_view.Loc("Str_Status_Added"), ev.Title), ev));
            }
            else
            {
                string previousDescription = _editing.Description;
                bool previousAllDay = _editing.AllDay;
                _editing.Title       = title;
                _editing.Start       = start;
                _editing.End         = end;
                _editing.AllDay      = _allDay;
                if (!preserveNominalDuration)
                {
                    _editing.DurationDays = 0;
                    _editing.DurationTimeTicks = 0;
                }
                _editing.Location    = _view.FieldLocation.Trim();
                _editing.Description = _view.FieldDescription.Trim();
                _editing.Attendees   = attendees;
                _editing.Categories  = EventStore.NormalizeCategories(_view.FieldCategories);
                int? previousReminder = _editing.ReminderMinutes;
                _editing.ReminderMinutes = _view.FieldReminder;
                MeetingInfo.SetFree(_editing, _view.FieldShowAsFree);
                IcsService.DropStaleKeptProperties(_editing, previousDescription, previousAllDay);
                IcsService.DropStaleAlarms(_editing, previousReminder);

                bool oneDateOfASeries = _store.GetSeriesMaster(_editing) != null;

                if (!oneDateOfASeries)
                {
                    // A plain appointment given a pattern BECOMES a series here, and a series
                    // whose pattern is set back to Never becomes a plain appointment again.
                    ApplyRepeatFromPanel(_editing);
                    if (TimeZones.Show && _view.FieldZoneId != _loadedZone) TimeZones.Apply(_editing, _view.FieldZoneId);
                    _store.Update(_editing);
                }
                else if (_view.EditWholeSeries)
                {
                    ApplyRepeatFromPanel(_editing);
                    _store.UpdateSeries(_editing);
                }
                else if (_view.EditFollowing)
                {
                    ApplyRepeatFromPanel(_editing);
                    _store.UpdateFollowing(_editing);
                }
                else
                {
                    _store.SaveOccurrence(_editing);
                }

                if (_store.LoadError != null) { _view.ShowError(_store.LoadError); return; }
                _view.SetStatus(WithOverlaps(string.Format(_view.Loc("Str_Status_Saved"), _editing.Title), _editing));
            }

            _baseline = null;   // saved: nothing left to lose
            _view.ClosePanel();
        }

        /// <summary>A saved appointment that shares busy time with others says so, and is saved
        /// anyway: overlapping on purpose is normal.</summary>
        private string WithOverlaps(string status, CalendarEvent saved)
        {
            var overlaps = _store.Overlapping(saved);
            if (overlaps.Count == 0) return status;
            string first = string.IsNullOrWhiteSpace(overlaps[0].Title) ? _view.Loc("Str_Cal_NoTitle") : overlaps[0].Title;
            return UiText.ThenSentence(status, overlaps.Count == 1
                ? string.Format(_view.Loc("Str_Status_Overlaps"), first)
                : string.Format(_view.Loc("Str_Status_OverlapsMore"), first, overlaps.Count - 1));
        }

        /// <summary>
        /// Turns the appointment being edited into a new one with the same details, ready to
        /// change and save. The copy is new: no imported UID, no organizer's meeting lines, so
        /// other calendars do not take it for the original.
        /// </summary>
        internal void Duplicate()
        {
            if (_editing == null) return;
            // One date of a series shows the series pattern in the hidden repeat fields. Its copy
            // is a single appointment on that date, so the pattern is cleared unless the whole
            // series was chosen.
            bool oneDate = _editing.IsOccurrence && !_view.EditWholeSeries && _store.GetSeriesMaster(_editing) != null;
            Edit(null);
            _nominalEnd = null;
            if (oneDate)
            {
                _loading = true;
                try { _view.ResetRepeat(); }
                finally { _loading = false; }
            }
            _view.Heading = _view.Loc("Str_Side_New");
            _view.CanDelete = false;
            _view.SeriesScopeVisible = false;
            _view.RepeatSectionVisible = true;
            _view.ShowZone(TimeZones.Show, true);
            _view.ShowMeeting(null);   // the copy is not the organizer's meeting
            _baseline = "";   // a copy nobody has saved yet is unsaved input
            _view.SetStatus(_view.Loc("Str_Status_Duplicated"));
            _view.Focus(AppointmentField.Title);
        }

        /// <summary>Saves the panel's details as a template named by the title. False, with the
        /// reason shown, when the title or times cannot be read.</summary>
        internal bool SaveTemplate()
        {
            string title = _view.FieldTitle.Trim();
            if (title.Length == 0) { Reject("Str_Tpl_NeedsTitle", AppointmentField.Title); return false; }
            if (CurrentStart() is not DateTime start) { RejectWithHint("Str_Err_StartDate", AppointmentField.StartDate); return false; }
            var end = start.AddHours(1);
            if (_allDay)
                // All-day keeps its days: the stored end is the midnight after the last one.
                end = TryParseDate(_view.FieldEndDate, out var lastDay) && lastDay.Date >= start.Date
                    ? CalendarDateSpan.ExclusiveAllDayEnd(start, lastDay) : start.AddDays(1);
            else if (TryParseDate(_view.FieldEndDate, out var endDate) && TryParseTime(_view.FieldEndTime, out var endTime) &&
                     endDate.Date + endTime > start)
                end = endDate.Date + endTime;
            string? error = _store.SaveTemplate(new CalendarEvent
            {
                Title = title, Location = _view.FieldLocation.Trim(), Description = _view.FieldDescription.Trim(),
                Categories = EventStore.NormalizeCategories(_view.FieldCategories), ReminderMinutes = _view.FieldReminder,
                AllDay = _allDay, Start = start, End = end,
            });
            if (error != null) { _view.ShowError(error); return false; }
            _view.SetStatus(string.Format(_view.Loc("Str_Status_TplSaved"), title));
            return true;
        }

        /// <summary>A new appointment on <paramref name="day"/> from a template: its details, its
        /// time of day and its length.</summary>
        internal void NewFromTemplate(CalendarEvent template, DateTime day)
        {
            var start = template.AllDay ? day.Date : day.Date + template.Start.TimeOfDay;
            if (!NewAt(start)) return;   // the draft question was answered Keep editing
            _loading = true;
            try
            {
                _view.FieldTitle = template.Title;
                _view.FieldLocation = template.Location;
                _view.FieldDescription = template.Description;
                _view.FieldCategories = template.Categories;
                _view.FieldReminder = template.ReminderMinutes;
                if (template.AllDay != _allDay) ToggleAllDay();
                var end = start + (template.End > template.Start ? template.End - template.Start : TimeSpan.FromHours(1));
                if (template.AllDay) end = start.AddDays(Math.Max(1, (template.End.Date - template.Start.Date).Days)).AddDays(-1);
                _view.FieldEndDate = DateFormatManager.Format(end);
                if (!template.AllDay) _view.FieldEndTime = FormatTime(end);
            }
            finally { _loading = false; }
            _followedStart = CurrentStart();
        }

        /// <summary>A new appointment filled in from a line typed in the sentence box. It opens in
        /// the panel and saves only when the user saves it. False when a draft was kept.</summary>
        internal bool NewFromQuickAdd(QuickAddResult line)
        {
            if (!NewAt(line.Start)) return false;
            _loading = true;
            try
            {
                _view.FieldTitle = line.Title;
                _view.FieldLocation = line.Location;
                _view.FieldCategories = line.Categories;
                if (line.AllDay != _allDay) ToggleAllDay();
                var end = line.AllDay ? line.End.Date : line.End;
                _view.FieldEndDate = DateFormatManager.Format(end);
                if (!line.AllDay) _view.FieldEndTime = FormatTime(end);
            }
            finally { _loading = false; }
            _followedStart = CurrentStart();
            return true;
        }

        /// <summary>
        /// Moves the appointment being edited by <paramref name="by"/> - start and end together -
        /// from the keyboard, the alternative to dragging it. Nothing happens while either time
        /// is half-typed.
        /// </summary>
        internal void Nudge(TimeSpan by)
        {
            if (CurrentStart() is not DateTime start) return;
            if (!TryParseDate(_view.FieldEndDate, out var endDate)) return;
            DateTime end;
            if (_allDay) end = endDate.Date;
            else if (TryParseTime(_view.FieldEndTime, out var endTime)) end = endDate.Date + endTime;
            else return;
            if (_allDay && Math.Abs(by.TotalDays) < 1) return;   // an all-day appointment moves by whole days
            _loading = true;
            try
            {
                _view.FieldStartDate = DateFormatManager.Format(start + by);
                _view.FieldEndDate = DateFormatManager.Format(end + by);
                if (!_allDay)
                {
                    _view.FieldStartTime = FormatTime(start + by);
                    _view.FieldEndTime = FormatTime(end + by);
                }
            }
            finally { _loading = false; }
            _followedStart = CurrentStart();
            SyncHighlightedSelection();
        }

        internal void Delete()
        {
            if (_editing == null) return;

            var master = _store.GetSeriesMaster(_editing);
            bool oneDateOfASeries = master != null;

            // The scope chips are already on screen and already say which it is, so the confirm
            // only has to state plainly what is about to go - it does not ask the question again.
            string detail = _view.Loc("Str_Dlg_DeleteDetail");
            if (oneDateOfASeries)
                detail = _view.Loc(_view.EditWholeSeries ? "Str_Dlg_DeleteSeriesDetail"
                    : _view.EditFollowing ? "Str_Dlg_DeleteFollowingDetail"
                    : "Str_Dlg_DeleteOneDateDetail");

            // Themed confirm, not a stock MessageBox.
            var dlg = new ConfirmDialog(
                string.Format(_view.Loc("Str_Dlg_DeleteMsg"), _editing.Title),
                detail,
                _view.Loc("Str_Btn_Delete")) { Owner = _view.Window };
            _asking = true;
            try { dlg.ShowDialog(); }
            finally { _asking = false; }
            if (!dlg.Confirmed)
            {
                if (!HasUnsavedChanges) LetIn();
                return;
            }

            var title = _editing.Title;

            if (oneDateOfASeries && _view.EditWholeSeries) _store.DeleteSeries(master!.Id);
            else if (oneDateOfASeries && _view.EditFollowing) _store.DeleteFollowing(_editing);
            else if (oneDateOfASeries)                     _store.DeleteOccurrence(_editing);
            else if (_editing.IsSeries)                    _store.DeleteSeries(_editing.Id);
            else                                           _store.Delete(_editing.Id);

            if (_store.LoadError != null) { _view.ShowError(_store.LoadError); return; }
            _view.SetStatus(string.Format(_view.Loc("Str_Status_Deleted"), title));
            _baseline = null;
            _view.ClosePanel();
        }

        /// <summary>Copies the panel's repeat settings onto an appointment.</summary>
        private void ApplyRepeatFromPanel(CalendarEvent ev)
        {
            ev.Repeat         = _view.FieldRepeat;
            ev.RepeatInterval = _view.FieldRepeatEveryN;
            ev.RepeatDays     = _view.FieldRepeat == RepeatFreq.Weekly
                                    ? _view.FieldRepeatDays
                                    : [];
            ev.RepeatMonthWeek = _view.FieldRepeat == RepeatFreq.Monthly ? _view.FieldRepeatMonthWeek : 0;
            ev.ExtraDates     = _view.FieldRepeat == RepeatFreq.None ? [] : [.. (_view.FieldRepeatExtraDates ?? []).Select(d => d.Date).Distinct()];
            ev.RepeatShift    = _view.FieldRepeat == RepeatFreq.None ? 0 : Math.Sign(_view.FieldRepeatShift);
            ev.RepeatCount    = _view.FieldRepeatCount;
            ev.RepeatUntil    = _view.FieldRepeatUntil;

            // No pattern means no leftovers. A series turned back into a plain appointment must
            // not keep the dates it used to skip, or turning the repeat back on later resurrects
            // deletions the user made in a schedule that no longer exists.
            if (ev.Repeat == RepeatFreq.None)
            {
                ev.RepeatInterval = 1;
                ev.RepeatCount    = 0;
                ev.RepeatUntil    = null;
                ev.SkipDates      = [];
            }
        }

        /// <summary>Fills the panel's repeat controls from an appointment (the series master when
        /// one date of a series is being edited).</summary>
        private void LoadRepeatFrom(CalendarEvent ev)
        {
            _view.FieldRepeat      = ev.Repeat;
            _view.FieldRepeatEveryN = ev.RepeatInterval > 0 ? ev.RepeatInterval : 1;
            _view.FieldRepeatDays  = [.. ev.RepeatDays ?? []];
            _view.FieldRepeatMonthWeek = ev.RepeatMonthWeek;
            _view.FieldRepeatExtraDates = [.. ev.ExtraDates ?? []];
            _view.FieldRepeatShift = ev.RepeatShift;
            if (ev.RepeatCount > 0) _view.FieldRepeatCount = ev.RepeatCount;
            else if (ev.RepeatUntil.HasValue) _view.FieldRepeatUntil = ev.RepeatUntil;
        }

        private void Reject(string key, AppointmentField field)
        {
            _view.ShowError(_view.Loc(key));
            _view.Focus(field);
        }

        private void RejectWithHint(string key, AppointmentField field)
        {
            _view.ShowError(_view.Loc(key) + " (" + DateFormatManager.Hint + ")");
            _view.Focus(field);
        }

        // ---- parsing ----

        private static DateTime PreserveDisplayedInstant(DateTime entered, DateTime original)
        {
            // The fields display minutes, so an unchanged value must retain hidden seconds
            // and the original daylight-saving occurrence of a repeated local hour.
            return MatchesDisplayedInstant(entered, original) ? original : entered;
        }

        private static bool MatchesDisplayedInstant(DateTime entered, DateTime original)
            => entered.Ticks == original.Ticks - original.Ticks % TimeSpan.TicksPerMinute;

        /// <summary>The time boxes use the display clock in one of the two forms TryParseTime reads
        /// back exactly, whatever the culture's own short time looks like.</summary>
        private static string FormatTime(DateTime value)
        {
            var culture = CultureInfo.CurrentCulture;
            return DateFormatManager.Uses12Hour(culture)
                ? value.ToString("h:mm tt", DateFormatManager.ClockFormat(culture))
                : value.ToString("HH:mm", culture);
        }

        /// <summary>
        /// Accepts what people actually type: "9", "9:30", "9:30 pm", "21:30", "0930".
        /// False only when nothing sensible can be read out of it.
        /// </summary>
        internal static bool TryParseTime(string raw, out TimeSpan time)
            => TryParseTime(raw, CultureInfo.CurrentCulture, out time);

        private static bool TryParseTime(string raw, CultureInfo culture, out TimeSpan time)
        {
            time = TimeSpan.Zero;
            raw = (raw ?? "").Trim();
            if (raw.Length == 0) return false;

            // "%H", not "H": a one-character format string is read as a STANDARD specifier, and
            // there is no standard "H", so the framework throws FormatException instead of
            // returning false. It was only reached once every earlier pattern had failed, which
            // is exactly what a bare "8" or a half-typed "8A" does, so typing an hour crashed the
            // app on the first keystroke (#14). The percent sign says "custom pattern".
            //
            // 24-hour patterns first. In cultures with no AM/PM designators (German among them)
            // an empty "tt" matches nothing and defaults to PM, so with the 12-hour patterns
            // ahead a bare "8" came back as 20:00. Nothing with a real "am"/"pm" on it can
            // match a 24-hour pattern, so the order costs those inputs nothing.
            string[] formats =
            [
                "H:mm", "HH:mm", "Hmm", "HHmm", "%H", "HH",
                "h:mm tt", "hh:mm tt", "h:mmtt", "hh:mmtt", "h tt", "htt"
            ];
            // The clock format adds AM/PM where the language has none, so a 12-hour time the
            // editor wrote in such a language reads back.
            if (DateTime.TryParseExact(raw, formats, culture,
                                       DateTimeStyles.None, out var dt) ||
                DateTime.TryParseExact(raw, formats, DateFormatManager.ClockFormat(culture),
                                       DateTimeStyles.None, out dt) ||
                DateTime.TryParse(raw, culture, DateTimeStyles.NoCurrentDateDefault, out dt) &&
                dt.Date == DateTime.MinValue.Date)   // a typed date is not a time
            {
                time = dt.TimeOfDay;
                return true;
            }
            return false;
        }

        internal static bool TryParseDate(string raw, out DateTime date)
            => DateFormatManager.TryParse(raw, out date);
    }
}

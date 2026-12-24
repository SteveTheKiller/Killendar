using System;
using System.Linq;
using Killendar.Features;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>
    /// The appointment panel is open on one computer while something arrives from another. What somebody typed stays in front of
    /// them and is never written over, and a panel that nobody has touched shows what's true now.
    /// </summary>
    [Collection("Calendar settings")]
    public sealed class AppointmentSyncTests : IDisposable
    {
        private static readonly DateTime Monday = new(2026, 1, 5, 9, 0, 0);
        private static CalendarEvent Dentist => new() { Title = "Dentist", Start = Monday, End = Monday.AddHours(1) };
        private static CalendarEvent Standup => new() { Title = "Standup", Start = Monday, End = Monday.AddMinutes(15), Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Monday], RepeatCount = 20 };

        private readonly SyncedCalendars _them = new();
        private SyncedCalendars.Pc _pc = null!, _laptop = null!;
        private readonly AppointmentTestView _view = new();
        private AppointmentEditor _editor = null!;
        private int _ended;

        public void Dispose() => _them.Dispose();

        private void Open(params CalendarEvent[] events)
        {
            (_pc, _laptop) = _them.Two(s => { foreach (var e in events) s.Add(e); });
            _editor = new AppointmentEditor(_view, _laptop.Store) { EditEnded = () => _ended++ };
            _view.StartChanged = _editor.StartEdited;
            _laptop.App.IsBeingEdited = _editor.IsBusyWith;
            _laptop.Store.Changed += () => { if (_laptop.App.Arriving) _editor.Arrived(); };
        }
        private static CalendarEvent On(EventStore store, string title, DateTime day) => store.GetOnDay(day).Single(e => e.Title == title).Clone();
        private void Arrives(Action<EventStore> change) { change(_pc.Store); Assert.Null(_pc.Store.LoadError); _pc.Sync(); _laptop.Sync(); }

        [Fact]
        public void APanelThatNobodyTouchedShowsWhatArrived()
        {
            Open(Dentist);
            Assert.True(_editor.Load(_laptop.Find("Dentist")));

            Arrives(s => { var e = s.Events.Single().Clone(); e.Title = "Doctor"; e.Start = e.Start.AddHours(2); e.End = e.End.AddHours(3); s.Update(e); });

            Assert.Equal("Doctor", _view.FieldTitle);
            Assert.True(AppointmentEditor.TryParseTime(_view.FieldStartTime, out var start)); Assert.Equal(TimeSpan.FromHours(11), start);
            Assert.True(AppointmentEditor.TryParseTime(_view.FieldEndTime, out var end)); Assert.Equal(TimeSpan.FromHours(13), end);
            Assert.False(_editor.HasUnsavedChanges);
            _view.FieldLocation = "Main Street";
            _editor.Save();
            _them.Sync();
            var one = Assert.Single(_pc.Store.Events); Assert.Equal(("Doctor", "Main Street", Monday.AddHours(2)), (one.Title, one.Location, one.Start));
        }

        [Fact]
        public void WhatSomebodyTypesStaysAndTheChangeWaitsUntilTheyStop()
        {
            Open(Dentist);
            _editor.Load(_laptop.Find("Dentist"));
            _view.FieldTitle = "Hairdresser";

            Arrives(s => { var e = s.Events.Single().Clone(); e.Title = "Doctor"; s.Update(e); });

            Assert.Equal("Hairdresser", _view.FieldTitle); Assert.Equal(["Dentist"], _laptop.Titles); Assert.Equal(0, _ended);
            _editor.Clear();
            Assert.Equal(1, _ended);
            _laptop.Sync();
            Assert.Equal(["Doctor"], _laptop.Titles);
            _editor.Load(_laptop.Find("Doctor")); _editor.Clear();
            Assert.Equal(1, _ended);   // nothing waited for that one
        }

        [Fact]
        public void WhatSomebodySavesStaysBesideWhatArrived()
        {
            Open(Dentist);
            _editor.Load(_laptop.Find("Dentist"));
            _view.FieldTitle = "Hairdresser";
            Arrives(s => { var e = s.Events.Single().Clone(); e.Title = "Doctor"; s.Update(e); });

            _editor.Save();
            Assert.Null(_view.Error);
            _them.Sync();

            Assert.Equal(2, _pc.Store.Events.Count);
            Assert.Single(_pc.Titles, t => t.StartsWith("Doctor", StringComparison.Ordinal));
            Assert.Single(_pc.Titles, t => t.StartsWith("Hairdresser", StringComparison.Ordinal));
        }

        [Fact]
        public void AnAppointmentThatWasDeletedElsewhereClosesThePanel()
        {
            Open(Dentist);
            _editor.Load(_laptop.Find("Dentist"));

            Arrives(s => s.Delete(s.Events.Single().Id));

            Assert.True(_view.Closed); Assert.False(_editor.IsEditingExisting); Assert.Empty(_laptop.Titles); Assert.False(_editor.HasUnsavedChanges);
            Assert.Equal("Str_Status_Deleted", _view.LastStatus);
        }

        [Fact]
        public void TypingInAnAppointmentThatWasDeletedElsewhereKeepsIt()
        {
            Open(Dentist);
            _editor.Load(_laptop.Find("Dentist"));
            _view.FieldTitle = "Hairdresser";

            Arrives(s => s.Delete(s.Events.Single().Id));

            Assert.False(_view.Closed); Assert.Equal(["Dentist"], _laptop.Titles);
            _editor.Save();
            Assert.Null(_view.Error);
            _them.Sync();
            Assert.Equal(["Hairdresser"], _pc.Titles);
        }

        [Fact]
        public void OneDateOfASeriesFollowsItsSeriesAndItsOwnChange()
        {
            Open(Standup); var third = Monday.AddDays(14);
            _editor.Load(On(_laptop.Store, "Standup", third));

            Arrives(s => { var e = On(s, "Standup", Monday); e.Title = "Daily"; s.UpdateSeries(e); });
            Assert.Equal("Daily", _view.FieldTitle);

            Arrives(s => { var e = On(s, "Daily", third); e.Location = "Kitchen"; e.Start = e.Start.AddDays(1); e.End = e.End.AddDays(1); s.SaveOccurrence(e); });
            Assert.Equal("Kitchen", _view.FieldLocation); Assert.Equal(DateFormatManager.Format(third.AddDays(1)), _view.FieldStartDate);

            _view.FieldTitle = "In the kitchen";
            _editor.Save();
            Assert.Null(_view.Error);
            _them.Sync();
            var changed = Assert.Single(_pc.Store.Events, e => e.IsOverride);
            Assert.Equal(("In the kitchen", "Kitchen", third.AddDays(1)), (changed.Title, changed.Location, changed.Start));
        }

        [Fact]
        public void ADateThatItsSeriesDoesNotHaveAnymoreClosesThePanel()
        {
            Open(Standup); var third = Monday.AddDays(14);
            _editor.Load(On(_laptop.Store, "Standup", third));

            Arrives(s => s.DeleteOccurrence(On(s, "Standup", third)));

            Assert.True(_view.Closed); Assert.False(_editor.IsEditingExisting); Assert.Single(_laptop.Store.Events);
        }

        [Fact]
        public void SomethingElseThatArrivesLeavesThePanelAlone()
        {
            Open(Dentist, new CalendarEvent { Title = "Lunch", Start = Monday.AddHours(3), End = Monday.AddHours(4) });
            _editor.Load(_laptop.Find("Dentist"));
            _view.ShowError("still here");   // filling the panel again takes it away, and the caret with it

            Arrives(s => { var e = s.Events.Single(x => x.Title == "Lunch").Clone(); e.Title = "Late lunch"; s.Update(e); });

            Assert.Contains("Late lunch", _laptop.Titles); Assert.Equal("still here", _view.Error); Assert.Equal("Dentist", _view.FieldTitle);
        }

        [Fact]
        public void ANewAppointmentIsNothingThatCouldArrive()
        {
            Open(Dentist);
            _editor.NewAt(Monday.AddDays(1));
            _view.FieldTitle = "Mine";

            Arrives(s => { var e = s.Events.Single().Clone(); e.Title = "Doctor"; s.Update(e); });

            Assert.Equal("Mine", _view.FieldTitle); Assert.Equal(["Doctor"], _laptop.Titles); Assert.True(_editor.HasUnsavedChanges);
        }
    }
}

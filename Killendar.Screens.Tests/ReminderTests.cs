using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>What the phone is told about reminders. It has to work from that alone while the app is closed.</summary>
    public sealed class ReminderTests
    {
        private const string Secret = "correct horse";

        private static CalendarEvent Show(int day = 13, int minutes = 15, string title = "Band practice")
        {
            var one = Phone.At(day, 15, title, place: "Garage");
            one.ReminderMinutes = minutes;
            return one;
        }

        private static DateTime At(int hour, int minute, int day = 13) => new DateTime(2026, 12, day, hour, minute, 0, DateTimeKind.Local).ToUniversalTime();

        private static void Plain() => Phone.Calendar("Family", null, Show());
        private static void Locked() => Phone.Calendar("Family", Secret, Show());

        private static async Task Unlock(Phone phone)
        {
            phone.Type("Password", Secret);
            phone.Tap("Unlock");
            await phone.Until(() => phone.App.Store.IsOpen);
        }

        [Fact]
        public Task AReminderComesAtItsTimeWithTitleTimeAndPlace() => Phone.Run(phone =>
        {
            Assert.True(phone.Host.Reminded > 0);
            Assert.Equal(At(14, 45), ReminderBook.Next(At(12, 0)));
            Assert.Empty(ReminderBook.Due(At(14, 44)));
            var due = Assert.Single(ReminderBook.Due(At(14, 45)));
            Assert.Equal("Band practice", due.Title);
            Assert.Contains("3:00 PM - 4:00 PM", due.Text);
            Assert.Contains("Garage", due.Text);
        }, Plain);

        [Fact]
        public Task ACalendarWithAPasswordGivesOnlyTheTime() => Phone.Run(async phone =>
        {
            await Unlock(phone);
            var due = Assert.Single(ReminderBook.Due(At(14, 45)));
            Assert.Equal("Reminder", due.Title);
            Assert.Contains("3:00 PM - 4:00 PM", due.Text);
            string file = File.ReadAllText(ReminderBook.FilePath);
            Assert.DoesNotContain("Band practice", file);
            Assert.DoesNotContain("Garage", file);
            phone.App.Lock();
            phone.Settle();
            Assert.Single(ReminderBook.Due(At(14, 45)));
        }, Locked);

        [Fact]
        public Task ASnoozeFromTheNotificationHoldsWhileTheAppIsOpen() => Phone.Run(phone =>
        {
            phone.Now = phone.Now.AddHours(2).AddMinutes(45);
            string key = ReminderBook.Due(At(14, 45)).Single().Key;
            ReminderBook.Snooze(key, 10, At(14, 45));
            phone.Settle();
            Assert.Equal(At(14, 55), ReminderBook.Next(At(14, 45)));
            Assert.Empty(phone.App.Store.DueReminders(At(14, 50).ToLocalTime()));
            Assert.Single(phone.App.Store.DueReminders(At(14, 55).ToLocalTime()));
        }, Plain);

        // The calendar is closed and locked, so the answer waits outside of it.
        [Fact]
        public Task AnAnswerGivenWhileLockedIsTakenInAfterThePassword() => Phone.Run(async phone =>
        {
            await Unlock(phone);
            phone.App.Lock();
            phone.Settle();
            phone.Now = phone.Now.AddHours(3);
            ReminderBook.Dismiss(ReminderBook.Due(At(15, 0)).Single().Key);
            Assert.Empty(ReminderBook.Due(At(15, 0)));
            phone.Settle();
            await Unlock(phone);
            Assert.Empty(phone.App.Store.DueReminders(At(15, 0).ToLocalTime()));
            Assert.Empty(ReminderBook.Due(At(15, 0)));
        }, Locked);

        [Fact]
        public Task ADeletedAppointmentRemindsNoLonger() => Phone.Run(phone =>
        {
            phone.App.Store.Delete(phone.App.Store.Events.Single().Id);
            phone.Settle();
            Assert.Null(ReminderBook.Next(At(12, 0)));
        }, Plain);

        [Fact]
        public Task WhatWasShownMakesNoSoundAgain() => Phone.Run(phone =>
        {
            phone.Now = phone.Now.AddHours(3);
            var due = ReminderBook.Due(At(15, 0)).Single();
            Assert.False(due.Shown);
            ReminderBook.MarkShown([due.Key]);
            phone.App.Store.Add(Phone.At(20, 9, "Other"));
            phone.Settle();
            Assert.True(ReminderBook.Due(At(15, 0)).Single().Shown);
        }, Plain);

        [Fact]
        public Task ARepeatingAppointmentGoesOnAfterAnAnswer() => Phone.Run(phone =>
        {
            Assert.Equal(At(14, 45), ReminderBook.Next(At(12, 0)));
            ReminderBook.Dismiss(ReminderBook.Due(At(14, 45)).Single().Key);
            phone.Settle();
            Assert.Equal(At(14, 45, 14), ReminderBook.Next(At(14, 45)));
            // Yesterday's is overtaken by today's.
            Assert.Single(ReminderBook.Due(At(14, 45, 15)));
        }, () => { var one = Show(); one.Repeat = RepeatFreq.Daily; Phone.Calendar("Family", null, one); });

        [Fact]
        public Task AnAllDayAppointmentRemindsTheDayBefore() => Phone.Run(phone =>
        {
            Assert.Equal(At(9, 0, 19), ReminderBook.Next(At(12, 0)));
            Assert.Contains("20", ReminderBook.Due(At(9, 0, 19)).Single().Text);
        }, () => { var one = Phone.Days(20, 1, "Birthday"); one.ReminderMinutes = 0; Phone.Calendar("Family", null, one); });

        [Fact]
        public Task ThePermissionIsAskedForOnceAndOnlyForAReminder() => Phone.Run(phone =>
        {
            phone.Host.Allowed = false;
            phone.App.Store.Add(Phone.At(20, 9, "Other"));
            phone.Settle();
            Assert.Equal(0, phone.Host.Asked);
            phone.App.Store.Add(Show());
            phone.Settle();
            phone.App.Store.Add(Show(14));
            phone.Settle();
            Assert.Equal(1, phone.Host.Asked);
            phone.App.OpenPanel();
            phone.Settle();
            phone.Tap("App Settings");
            phone.Tap("Notifications are off");
            Assert.Equal(2, phone.Host.Asked);
            phone.Picture("settings-notify-off");
        }, () => Phone.Calendar("Family", null));

        [Fact]
        public Task ATappedNotificationOpensItsDay() => Phone.Run(async phone =>
        {
            await Unlock(phone);
            string key = ReminderBook.Due(At(14, 45, 20)).Single().Key;
            phone.App.Lock();
            phone.App.OpenReminder(key);
            phone.Settle();
            Assert.False(phone.App.Store.IsOpen);
            await Unlock(phone);
            Assert.Equal(ViewKind.Day, phone.App.Calendar.Kind);
            Assert.Equal(new DateTime(2026, 12, 20), phone.App.Calendar.Chosen);
            Assert.Empty(ReminderBook.Due(At(14, 45, 20)));
        }, () => Phone.Calendar("Family", Secret, Show(20)));

        [Fact]
        public Task ADeletedCalendarRemindsNoLonger() => Phone.Run(phone =>
        {
            phone.App.PutAway();
            EventStore.DeleteKillendar(EventStore.ActiveFile);
            phone.App.OpenCalendar();
            phone.Settle();
            Assert.Null(ReminderBook.Next(At(12, 0)));
        }, Plain);

        // The plan was made on another clock, as after a flight with the app closed.
        [Fact]
        public Task AfterAJourneyTheTimeIsTheOneOnTheClock() => Phone.Run(phone =>
        {
            var one = ReminderBook.Due(At(14, 45)).Single();
            ReminderBook.Plan([one with { Offset = one.Offset + 60, Text = "from before" }], ReminderBook.Words);
            string text = ReminderBook.Due(At(14, 45)).Single().Text.Replace('\u202F', ' ');   // off Windows a narrow space stands before PM
            Assert.Contains("3:00 PM - 4:00 PM", text);
            Assert.Contains("Garage", text);
        }, Plain);
    }
}

using System;
using System.Linq;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    // S17: meeting details Killendar keeps from imports, shown and used safely.
    [Collection("Calendar settings")]
    public sealed class MeetingInfoRegressionTests
    {
        private static CalendarEvent Imported(params string[] kept) => new()
        {
            Title = "Planning", Start = new DateTime(2026, 10, 22, 9, 0, 0), End = new DateTime(2026, 10, 22, 10, 0, 0),
            KeptProperties = [.. kept],
        };

        [Fact]
        public void ReadsOrganizerRepliesAndPrivacy()
        {
            var info = MeetingInfo.From(Imported(
                "ORGANIZER;CN=\"Boss, The\":mailto:boss@example.com",
                "ATTENDEE;CN=Pat;PARTSTAT=ACCEPTED:mailto:pat@example.com",
                "ATTENDEE;PARTSTAT=DECLINED;CN=Sam:mailto:sam@example.com",
                "ATTENDEE;PARTSTAT=TENTATIVE:mailto:kim@example.com",
                "ATTENDEE:mailto:lee@example.com",
                "CLASS:PRIVATE"));

            Assert.NotNull(info);
            Assert.Equal("Boss, The", info!.OrganizerName);
            Assert.Equal("boss@example.com", info.OrganizerAddress);
            Assert.Equal([MeetingReply.Accepted, MeetingReply.Declined, MeetingReply.Tentative, MeetingReply.NeedsAction],
                info.Attendees.Select(a => a.Reply));
            Assert.Equal("Pat", info.Attendees[0].Name);
            Assert.True(info.Private);
        }

        [Fact]
        public void PlainAppointmentHasNoMeeting()
            => Assert.Null(MeetingInfo.From(Imported()));

        [Theory]
        [InlineData("URL:https://meet.example.com/abc", "https://meet.example.com/abc")]
        [InlineData("X-MICROSOFT-SKYPETEAMSMEETINGURL:https://teams.microsoft.com/l/meetup-join/x", "https://teams.microsoft.com/l/meetup-join/x")]
        [InlineData("URL:javascript:alert(1)", null)]
        [InlineData("URL:file:///C:/Windows/System32/calc.exe", null)]
        [InlineData(@"URL:\\server\share\run.exe", null)]
        [InlineData("URL:https://teams.microsoft.com/x\" --flag", null)]
        [InlineData("URL:https://meet.example.com/a b", null)]
        [InlineData("URL:https://meet.example.com/a\tb", null)]
        [InlineData("URL:https://Meet.Example.com/abc", "https://meet.example.com/abc")]
        public void OnlyWebLinksCanBeJoined(string kept, string? link)
            => Assert.Equal(link, MeetingInfo.From(Imported(kept, "ORGANIZER:mailto:a@example.com"))!.Link);

        [Theory]
        [InlineData("https://teams.microsoft.com/x\" --flag", null)]
        [InlineData("https://meet.example.com/a%20b", "https://meet.example.com/a%20b")]
        [InlineData("https://Meet.Example.com/abc", "https://meet.example.com/abc")]
        [InlineData("mailto:a@example.com", null)]
        public void JoinHandsTheShellOnlyTheNormalizedAddress(string raw, string? launched)
            => Assert.Equal(launched, MeetingInfo.LaunchUri(raw));

        [Fact]
        public void FindsAMeetingLinkInTheLocation()
        {
            var ev = Imported("ORGANIZER:mailto:a@example.com");
            ev.Location = "Online: https://zoom.us/j/123456?pwd=x and dial-in";
            Assert.Equal("https://zoom.us/j/123456?pwd=x", MeetingInfo.From(ev)!.Link);
        }

        [Fact]
        public void ShowAsFreeWritesTheStandardLineAndRoundTrips()
        {
            var ev = Imported();
            MeetingInfo.SetFree(ev, true);
            Assert.True(MeetingInfo.IsFree(ev));
            string ics = IcsService.BuildIcs([ev]);
            Assert.Contains("TRANSP:TRANSPARENT", ics);
            Assert.True(MeetingInfo.IsFree(Assert.Single(IcsService.ParseText(ics).Events)));

            MeetingInfo.SetFree(ev, false);
            Assert.False(MeetingInfo.IsFree(ev));
        }

        [Fact]
        public void EditorSavesShowAsFree()
        {
            using var fixture = new AppointmentFixture();
            fixture.Editor.NewAt(new DateTime(2026, 10, 22, 9, 0, 0));
            fixture.View.FieldTitle = "Focus";
            fixture.View.FieldShowAsFree = true;

            fixture.Editor.Save();

            Assert.True(MeetingInfo.IsFree(Assert.Single(fixture.Store.Events)));
        }

        // KD-C review BF-011: an EMAIL reminder's ATTENDEE is who it writes to, not a guest.
        [Fact]
        public void AnEmailAlarmDoesNotMakeAMeeting()
        {
            var plain = Imported("BEGIN:VALARM", "ACTION:EMAIL", "TRIGGER:-PT15M", "ATTENDEE:mailto:me@example.com", "END:VALARM");
            Assert.Null(MeetingInfo.From(plain));

            var meeting = MeetingInfo.From(Imported("ORGANIZER:mailto:boss@example.com", "ATTENDEE:mailto:pat@example.com",
                "BEGIN:VALARM", "ACTION:EMAIL", "ATTENDEE:mailto:me@example.com", "END:VALARM"));
            Assert.Equal("pat@example.com", Assert.Single(meeting!.Attendees).Address);
        }
    }
}

using System.Text;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>Calendar files that come from other apps and go to them.</summary>
    public sealed class TransferTests
    {
        private static void Family() => Phone.Calendar("Family", null, Phone.At(13, 9, "Family reunion"));
        private static void Locked() => Phone.Calendar("Private", "correct horse", Phone.At(13, 9, "Dentist"));

        private static string Event(string uid, string title, int day, string more = "") =>
            $"BEGIN:VEVENT\r\nUID:{uid}\r\nDTSTAMP:20261201T000000Z\r\nDTSTART:202612{day:00}T140000\r\nDTEND:202612{day:00}T150000\r\nSUMMARY:{title}\r\n{more}END:VEVENT\r\n";

        private static MemoryStream Ics(params string[] events) =>
            new(Encoding.UTF8.GetBytes("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Test//EN\r\n" + string.Concat(events) + "END:VCALENDAR\r\n"));

        [Fact]
        public Task AnInvitationIsAddedAndShown() => Phone.Run(async phone =>
        {
            _ = Transfer.Receive(phone.App, Ics(Event("a@test", "Concert", 18)), "invite.ics");
            await phone.Until(() => phone.Shows("Concert"));
            Assert.True(phone.Shows("Appointments imported: 1"));
            Assert.Equal(new DateTime(2026, 12, 18), phone.App.Calendar.Chosen);
            Assert.Empty(Directory.GetFileSystemEntries(phone.Host.CacheFolder, "incoming*"));
        }, Family);

        // Android hands over a name without an ending often enough.
        [Fact]
        public Task AFileWithoutAnEndingIsKnownByWhatIsInIt() => Phone.Run(async phone =>
        {
            _ = Transfer.Receive(phone.App, Ics(Event("a@test", "Concert", 18)), "attachment");
            await phone.Until(() => phone.Shows("Concert"));
        }, Family);

        [Fact]
        public Task ItAsksFirstWhenSomethingWouldBeLeftOut() => Phone.Run(async phone =>
        {
            var file = new[] { Event("a@test", "Concert", 18), Event("b@test", "Rehearsal", 17) };
            _ = Transfer.Receive(phone.App, Ics(file[0]), "one.ics");
            await phone.Until(() => phone.Shows("Concert"));
            _ = Transfer.Receive(phone.App, Ics(file), "two.ics");
            await phone.Until(() => phone.Shows("Import appointments (1)?"));
            Assert.True(phone.Shows("Already in this Killendar, will be skipped: 1"));
            phone.Picture("import-question");
            phone.Tap("Cancel");
            phone.Settle();
            Assert.Equal(2, phone.App.Store.Events.Count);
            _ = Transfer.Receive(phone.App, Ics(file), "two.ics");
            await phone.Until(() => phone.Shows("Import appointments (1)?"));
            phone.Tap("Import");
            await phone.Until(() => phone.App.Store.Events.Count == 3);
        }, Family);

        [Fact]
        public Task ItWaitsForThePassword() => Phone.Run(async phone =>
        {
            await Transfer.Receive(phone.App, Ics(Event("a@test", "Concert", 13)), "invite.ics");
            phone.Settle();
            Assert.False(phone.Shows("Concert"));
            phone.Type("Password", "correct horse");
            phone.Tap("Unlock");
            await phone.Until(() => phone.Shows("Concert") && phone.Shows("Dentist"));
        }, Locked);

        [Fact]
        public Task ALockDuringTheQuestionLosesNothing() => Phone.Run(async phone =>
        {
            phone.Type("Password", "correct horse");
            phone.Tap("Unlock");
            await phone.Until(() => phone.Shows("Dentist"));
            _ = Transfer.Receive(phone.App, Ics(Event("a@test", "Concert", 13), Event("c@test", "Off", 13, "STATUS:CANCELLED\r\n")), "invite.ics");
            await phone.Until(() => phone.Shows("Import appointments (1)?"));
            phone.App.Lock();
            phone.Settle();
            Assert.False(phone.Shows("Concert") || phone.Shows("Import appointments"));
            phone.Type("Password", "correct horse");
            phone.Tap("Unlock");
            await phone.Until(() => phone.Shows("Import appointments (1)?"));
            phone.Tap("Import");
            await phone.Until(() => phone.Shows("Concert"));
        }, Locked);

        [Fact]
        public Task AListOfAnotherKindIsRefusedWithTheReason() => Phone.Run(async phone =>
        {
            _ = Transfer.Receive(phone.App, new MemoryStream("Name,Phone\r\nDave,555\r\n"u8.ToArray()), "contacts.csv");
            await phone.Until(() => phone.Shows("This is not an Outlook-format CSV"));
            Assert.Single(phone.App.Store.Events);
        }, Family);

        // ---- Out ----

        private static void Busy() => Phone.Calendar("Family", null, Phone.At(13, 9, "Family reunion", place: "Mel's"), Phone.At(20, 9, "=Sum", month: 11), Phone.At(5, 10, "Inventory", month: 1, year: 2027));

        private static void Export(Phone phone)
        {
            phone.OpenPanel();
            phone.Tap("Export appointments");
        }

        private static async Task<string> Shared(Phone phone)
        {
            await phone.Until(() => phone.Host.Shared.Count > 0);
            return File.ReadAllText(phone.Host.Shared[^1]);
        }

        [Fact]
        public Task TheWholeCalendarIsShared() => Phone.Run(async phone =>
        {
            Export(phone);
            phone.Picture("export");
            phone.Tap("Share");
            string file = await Shared(phone);
            Assert.Equal("killendar-2026-12-13.ics", Path.GetFileName(phone.Host.Shared[0]));
            Assert.True(file.Contains("Family reunion") && file.Contains("Inventory"));
            Assert.True(phone.Shows("Appointments exported: 3"));
            Assert.Null(phone.App.Front);
        }, Busy);

        [Fact]
        public Task OnlyTheChosenDatesAreShared() => Phone.Run(async phone =>
        {
            Export(phone);
            phone.Tap("Date range");   // this month, to begin with
            phone.Picture("export-range");
            phone.Tap("Share");
            string file = await Shared(phone);
            Assert.True(file.Contains("Family reunion") && !file.Contains("Inventory") && !file.Contains("=Sum"));
        }, Busy);

        [Fact]
        public Task ASpreadsheetSaysWhatItDoesToFormulas() => Phone.Run(async phone =>
        {
            Export(phone);
            phone.Tap("CSV files");
            phone.Tap("Share");
            await phone.Until(() => phone.Shows("CSV text that could be a formula"));
            phone.Tap("Export");
            Assert.Contains("'=Sum", await Shared(phone));
            Assert.EndsWith(".csv", phone.Host.Shared[0]);
        }, Busy);

        [Fact]
        public Task AWebPageHasTheLayoutAndThePlacesThatWereChosen() => Phone.Run(async phone =>
        {
            Export(phone);
            phone.Tap("Web page");
            phone.Tap("Agenda");
            phone.Tap("Include locations");
            phone.Picture("export-page");
            phone.Tap("Share");
            string file = await Shared(phone);
            Assert.True(file.Contains("Family reunion") && !file.Contains("Mel's"));
            Assert.Equal("Agenda;", Settings.Get(HtmlOptions.Setting));
        }, Busy);

        [Fact]
        public Task AnEncryptedOneWarnsUntilToldNotTo() => Phone.Run(async phone =>
        {
            phone.Type("Password", "correct horse");
            phone.Tap("Unlock");
            await phone.Until(() => phone.Shows("Dentist"));
            Export(phone);
            phone.Tap("Share");
            await phone.Until(() => phone.Shows("Export from an encrypted Killendar?"));
            phone.Picture("export-warning");
            phone.Tap("Don't remind me again");
            phone.Tap("Cancel");
            phone.Settle();
            Assert.Empty(phone.Host.Shared);
            phone.Tap("Share");
            await phone.Until(() => phone.Shows("Export from an encrypted Killendar?"));   // calling it off is not an answer for good
            phone.Tap("Don't remind me again");
            phone.Tap("Export");
            await Shared(phone);
            Export(phone);
            phone.Tap("Share");
            await phone.Until(() => phone.Host.Shared.Count == 2);
        }, Locked);

        [Fact]
        public Task AnEmptyOneHasNothingToExport() => Phone.Run(phone =>
        {
            Export(phone);
            Assert.True(phone.Shows("Nothing to export"));
        }, () => Phone.Calendar("Family", null));

        // Everything the page has fits next to its neighbor in every width, language and theme.
        [Theory]
        [InlineData("Light", "En", 360, 720, "export-light")]
        [InlineData("TrashPolka", "De", 360, 720, "export-polka")]
        [InlineData("98SE", "Ar", 360, 720, "export-arabic")]
        [InlineData("Black", "En", 720, 360, "export-landscape")]
        public Task ItLooksRightEverywhere(string theme, string language, double width, double height, string name) => Phone.Run(phone =>
        {
            phone.App.OpenPanel();
            phone.Picture(name + "-panel");
            phone.App.ClosePanel();
            var page = new ExportPage(phone.App);
            phone.App.Show(page);
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Exp_Range"]);
            phone.Tap(phone.App.Kit.W["Dlg_ExportFilter"].Split('|')[4].Split('(')[0].Trim());
            phone.Picture(name);
            Assert.True(phone.Shows(phone.App.Kit.W["Exp_PageHead"]));
        }, () => { Busy(); Settings.Set("Theme", theme); Settings.Set("Locale", language); }, width, height);

        [Fact]
        public Task OneAppointmentIsShared() => Phone.Run(async phone =>
        {
            phone.Tap("Family reunion, 9:00 AM - 10:00 AM, Mel's");
            // What an icon says alone has no words on the screen. Screen readers find it by its name.
            foreach (string name in new[] { "Share", "Save", "Delete" }) Assert.True(phone.Find(name).IsVisible && !phone.Texts().Contains(name), name);
            phone.Tap("Share");
            string file = await Shared(phone);
            Assert.Equal("Family reunion.ics", Path.GetFileName(phone.Host.Shared[0]));
            Assert.True(file.Contains("Family reunion") && !file.Contains("Inventory"));
        }, Busy);

        [Fact]
        public Task AKillendarStillBecomesAFileOfItsOwn() => Phone.Run(async phone =>
        {
            _ = Transfer.Receive(phone.App, new MemoryStream(Phone.Bytes()), "Work.kcal");
            await phone.Until(() => EventStore.ActiveFile == "Work.kcal" && phone.Shows("Family reunion"));
        }, Family);
    }
}

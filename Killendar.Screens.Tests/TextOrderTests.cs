using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>
    /// An Arabic, Hebrew, Persian or Urdu text goes from right to left, and a date, an English AM or a name in it from left to
    /// right. What counts is where each sign stands on the screen, so that's what is read here.
    /// </summary>
    public sealed partial class TextOrderTests
    {
        /// <summary>A text as its signs stand on the screen, line by line and from left to right.</summary>
        private static string Seen(TextBlock text)
        {
            var signs = new List<(double Y, double X, char Sign)>();
            for (int i = 0; i < text.Text!.Length; i++)
                if (!Unseen().IsMatch(text.Text[i].ToString()) && text.TextLayout.HitTestTextRange(i, 1).ToArray() is [var at, ..]) signs.Add((at.Y, at.X, text.Text[i]));
            return new string([.. signs.OrderBy(s => s.Y).ThenBy(s => s.X).Select(s => s.Sign)]);
        }
        [GeneratedRegex("[\u200E\u200F\u2066\u2069]")]
        private static partial Regex Unseen();

        private static string[] Seen(Phone phone) => [.. phone.App.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text?.Length > 0).Select(Seen)];
        private static void Sees(Phone phone, string part) => Assert.True(Seen(phone).Any(t => t.Contains(part, StringComparison.Ordinal)), $"\"{part}\" isn't in: " + string.Join(" | ", Seen(phone)));

        private static Action In(string language) => () =>
        {
            Phone.Calendar("Family", null, Phone.At(13, 15, "Dentist"));
            Settings.Set("Locale", language);
        };

        [Theory]
        [InlineData("Ar", "؟Kitchen-PC")]
        [InlineData("HeIL", "?Kitchen-PC")]
        [InlineData("FaIR", null)]
        [InlineData("UrPK", null)]
        [InlineData("EnUS", "Kitchen-PC?")]
        public Task TheSyncPageKeepsDatesAndLastSignsInOrder(string language, string? question) => SyncPageTests.Run(async (phone, second) =>
        {
            string W(string name) => phone.App.Kit.W.Whole("Str_Sync_" + name);
            string Code() => phone.Texts().First(t => AnyCode().IsMatch(t));
            string last = W("Last").Split('{')[0].Trim();
            await phone.Until(() => phone.App.Sync!.Host.IsOff);
            SyncingPage.Show(phone.App);
            phone.Settle();
            phone.Tap(W("TurnOn"));
            await phone.Until(() => phone.Texts().Any(AnyCode().IsMatch));
            Dated("invite");
            await second.Desk.Enter(Code());
            await second.Desk.Join();
            await phone.Until(() => phone.Shows(SecondDevice.Name));
            phone.Tap(phone.App.Kit.W["Btn_Add"]);
            await phone.Until(() => phone.Shows(W("CodeSaved")));
            phone.Tap(W("CodeSaved"));
            await phone.Until(() => phone.Texts().Count(t => t.StartsWith(last, StringComparison.Ordinal)) == 2);
            Dated("status");
            phone.Tap(phone.App.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b)?.StartsWith(W("RemoveDevice"), StringComparison.Ordinal) == true));
            phone.Picture($"order-{language}-lock");
            if (question != null) Sees(phone, question);

            void Dated(string name)
            {
                phone.Picture($"order-{language}-{name}");
                // The day is written the same way everywhere. An English clock stands behind it as on every English clock.
                Assert.Contains(Seen(phone), t => Day().IsMatch(t));
                if (language is "UrPK" or "EnUS") Assert.Contains(Seen(phone), t => DayAndClock().IsMatch(t));
                Assert.DoesNotContain(Seen(phone), t => Turned().IsMatch(t));
            }
        }, In(language), 400, 900);

        [GeneratedRegex("^([0-9A-Z]{4}-){6}[0-9A-Z]{4}$")]
        private static partial Regex AnyCode();
        [GeneratedRegex("20[0-9]{2}-[0-9]{2}-[0-9]{2}")]
        private static partial Regex Day();
        [GeneratedRegex("20[0-9]{2}-[0-9]{2}-[0-9]{2} [0-9]{1,2}:[0-9]{2} [AP]M")]
        private static partial Regex DayAndClock();
        [GeneratedRegex("[0-9]{2}-[0-9]{2}-20[0-9]{2}|[AP]M [0-9]")]
        private static partial Regex Turned();

        // Urdu writes AM and PM in English letters, although its region reads from right to left.
        [Fact]
        public Task AnEnglishClockStaysInOrderInUrdu() => Phone.Run(phone =>
        {
            phone.Picture("order-clock-month");
            Sees(phone, "3:00 PM");
            phone.App.Calendar.Show(ViewKind.Week, new DateTime(2026, 12, 13));
            phone.Picture("order-clock-week");
            Sees(phone, "9 AM");
            phone.App.Show(new EditorPage(phone.App, Draft.Of(phone.App.Store, phone.App.Store.Events.Single())));
            phone.Picture("order-clock-editor");
            Sees(phone, "4:00 PM");
            Assert.DoesNotContain(Seen(phone), t => Turned().IsMatch(t));
        }, In("UrPK"));

        [Theory]
        [InlineData("Ar")]
        [InlineData("HeIL")]
        [InlineData("FaIR")]
        [InlineData("UrPK")]
        [InlineData("EnUS")]
        public Task TheExportsQuestionKeepsBothDatesInOrder(string language) => Phone.Run(async phone =>
        {
            var w = phone.App.Kit.W;
            phone.App.Show(new ExportPage(phone.App));
            phone.Settle();
            phone.Tap(w["Dlg_ExportFilter"].Split('|')[2].Split('(')[0].Trim());   // a calendar file keeps a series whole and asks nothing
            phone.Tap(w["Phone_SaveCopy"]);
            await phone.Until(() => phone.Shows(w["Exp_ForeverRange"].Split('{')[0].Trim()));
            phone.Picture($"order-{language}-export");
            Assert.Contains(Seen(phone), t => Day().Count(t) == 2);
        }, () =>
        {
            var daily = Phone.At(1, 9, "Pills");
            daily.Repeat = Models.RepeatFreq.Daily;
            Phone.Calendar("Family", null, daily);
            Settings.Set("Locale", language);
        });

        [Theory]
        [InlineData("HeIL", "?\"Dentist\"")]
        [InlineData("Ar", "؟\"Dentist\"")]
        [InlineData("EnUS", "\"Dentist\"?")]
        public Task TheQuestionMarkStandsBehindTheTitle(string language, string question) => Phone.Run(phone =>
        {
            phone.App.Show(new EditorPage(phone.App, Draft.Of(phone.App.Store, phone.App.Store.Events.Single())));
            phone.Settle();
            phone.Tap(phone.App.Kit.W["Btn_Delete"]);
            phone.Picture($"order-{language}-delete");
            Sees(phone, question);
        }, In(language));

        [Fact]
        public Task TheLastBackupIsInOrderInUrdu() => Phone.Run(phone =>
        {
            Settings.Set(PhoneBackup.FolderSetting, "there");
            Settings.Set(PhoneBackup.LastSetting(EventStore.ActiveFile), "2026-12-12T12:00:00.0000000Z");
            phone.App.Show(new BackupsPage(phone.App));
            phone.Picture("order-UrPK-backup");
            Assert.Contains(Seen(phone), t => Regex.IsMatch(t, "1[1-3]/12/2026 [0-9]{1,2}:00 [AP]M"));
        }, In("UrPK"));

        /// <summary>A mark that nobody sees stands before the last sign, and only where it's needed.</summary>
        [Fact]
        public void OnlyTextsThatNeedItGetAMark()
        {
            const string mark = "\u200F";
            var hebrew = new Words("HeIL");
            Assert.EndsWith("{0}" + mark + "?", hebrew["Sync_RemoveHead"], StringComparison.Ordinal);
            Assert.DoesNotContain(mark, hebrew["Sync_UpToDate"], StringComparison.Ordinal);
            Assert.DoesNotContain(mark, new Words("EnUS")["Sync_RemoveHead"], StringComparison.Ordinal);
        }
    }
}

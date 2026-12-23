using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>Making, opening, locking and looking after the files.</summary>
    public sealed class StartTests
    {
        private static void Locked() => Phone.Calendar("Private", "correct horse", Phone.At(13, 15, "Dentist"));

        [Fact]
        public Task TheFirstStartMakesAKillendarOfItsOwn() => Phone.Run(async phone =>
        {
            Assert.Empty(EventStore.ListKillendars());
            phone.Picture("welcome");
            phone.Tap("New Killendar");
            phone.Type("Name", "Family");
            phone.Tap("Create");
            await phone.Until(() => phone.Shows("December 2026"));
            Assert.Equal(["Family.kcal"], EventStore.ListKillendars());
            Assert.False(phone.Host.Hidden);
        });

        [Fact]
        public Task ANewOneCanHaveAPasswordFromTheStart() => Phone.Run(async phone =>
        {
            phone.Tap("New Killendar");
            phone.Type("Name", "Family");
            phone.Type("Password (optional)", "one");
            phone.Type("Confirm password", "two");
            phone.Tap("Create");
            Assert.True(phone.Shows("The two passwords do not match"));
            Assert.Empty(EventStore.ListKillendars());
            phone.Type("Confirm password", "one");
            phone.Tap("Create");
            await phone.Until(() => phone.Shows("December 2026"));
            Assert.True(EventStore.ActiveIsEncrypted());
            Assert.True(phone.Host.Hidden);
        });

        [Fact]
        public Task ALockedOneShowsNothingUntilThePasswordIsRight() => Phone.Run(async phone =>
        {
            Assert.True(phone.Shows("Private.kcal"));
            Assert.False(phone.Shows("Dentist"));
            phone.Picture("unlock");
            phone.Type("Password", "wrong");
            phone.Tap("Unlock");
            await phone.Until(() => phone.Shows("That password did not work"));
            phone.Type("Password", "correct horse");
            phone.Tap("Unlock");
            await phone.Until(() => phone.Shows("Dentist"));
            Assert.True(phone.Host.Hidden);
        }, Locked);

        [Fact]
        public Task AFingerOpensItAndAChangedFingerAsksForThePassword() => Phone.Run(async phone =>
        {
            await phone.Until(() => phone.Shows("The fingerprints on this phone have changed"));
            Assert.False(phone.Shows("Dentist"));
        }, Locked, finger: new TestFinger { Drops = true, Kept = { ["Private.kcal"] = "correct horse" } });

        [Fact]
        public Task AFingerOpensIt() => Phone.Run(phone => phone.Until(() => phone.Shows("Dentist")),
            Locked, finger: new TestFinger { Kept = { ["Private.kcal"] = "correct horse" } });

        [Fact]
        public Task ItLocksWithTheScreenAndAfterFiveMinutesElsewhere() => Phone.Run(async phone =>
        {
            async Task Unlock()
            {
                phone.Type("Password", "correct horse");
                phone.Tap("Unlock");
                await phone.Until(() => phone.Shows("Dentist"));
            }
            await Unlock();
            phone.App.Left();
            phone.Now += TimeSpan.FromMinutes(4);
            phone.App.Returned();
            phone.Settle();
            Assert.True(phone.Shows("Dentist"));
            phone.App.Left();
            phone.Now += TimeSpan.FromMinutes(5);
            phone.App.Returned();
            phone.Settle();
            Assert.False(phone.Shows("Dentist"));
            await Unlock();
            phone.App.ScreenLocked();
            phone.Settle();
            Assert.False(phone.Shows("Dentist"));
            Assert.False(phone.App.Store.IsOpen);
        }, Locked);

        // A calendar in use that is gone must not come back as an empty one under its name.
        [Fact]
        public Task AMissingFileIsNotMadeAgain() => Phone.Run(phone =>
        {
            Assert.True(phone.Shows("Family reunion"));
            Assert.Equal(["Family.kcal"], EventStore.ListKillendars());
        }, () => { Phone.Calendar("Family", null, Phone.At(13, 9, "Family reunion")); EventStore.SetActive("Gone.kcal"); });

        [Fact]
        public Task OneCanBeRenamedSharedAndDeleted() => Phone.Run(async phone =>
        {
            phone.OpenPanel();
            phone.Tap("Killendars");
            phone.Picture("files");
            phone.Tap("Family.kcal, Actions");
            phone.Tap("Share");
            string shared = Assert.Single(phone.Host.Shared);
            Assert.Equal("Family.kcal", Path.GetFileName(shared));
            Assert.Equal(Phone.Bytes(), File.ReadAllBytes(shared));
            phone.Tap("Family.kcal, Actions");
            phone.Tap("Rename");
            phone.Type("Rename", "Home");
            phone.Tap("OK");
            await phone.Until(() => phone.Shows("Family reunion") && EventStore.ActiveFile == "Home.kcal");
            phone.OpenPanel();
            phone.Tap("Killendars");
            phone.Tap("Home.kcal, Actions");
            phone.Tap("Delete");
            phone.Tap("Delete");
            await phone.Until(() => EventStore.ListKillendars().Count == 0);
            Assert.False(phone.Shows("Family reunion"));
            phone.Find("New Killendar");
        }, () => Phone.Calendar("Family", null, Phone.At(13, 9, "Family reunion")));

        [Fact]
        public async Task OnlyAKillendarIsBroughtIn()
        {
            await Phone.Run(async phone =>
            {
                byte[] real = Phone.Bytes();
                Assert.Equal("Work.kcal", await Calendars.Import(new MemoryStream(real), "Work.kcal", phone.Host.CacheFolder));
                Assert.Equal("Work-2.kcal", await Calendars.Import(new MemoryStream(real), "Work.kcal", phone.Host.CacheFolder));
                await Assert.ThrowsAsync<InvalidDataException>(() => Calendars.Import(new MemoryStream("Subject,Start Date"u8.ToArray()), "list.csv", phone.Host.CacheFolder));
                await Assert.ThrowsAsync<InvalidDataException>(() => Calendars.Import(new MemoryStream(), "empty.kcal", phone.Host.CacheFolder));
                Assert.Equal(["Family.kcal", "Work-2.kcal", "Work.kcal"], EventStore.ListKillendars().Order(StringComparer.Ordinal));
            }, () => Phone.Calendar("Family", null, Phone.At(13, 9, "Family reunion")));
        }

        [Fact]
        public Task ThePasswordCanBeSetAndTakenOff() => Phone.Run(async phone =>
        {
            phone.OpenPanel();
            phone.Tap("Encrypt this Killendar");
            phone.Type("Password", "new one");
            phone.Type("Confirm password", "new one");
            phone.Tap("Encrypt");
            await phone.Until(() => phone.Shows("This Killendar is now encrypted"));
            Assert.True(EventStore.ActiveIsEncrypted());
            Assert.True(phone.Shows("Family reunion"));
            phone.OpenPanel();
            phone.Tap("Change or remove password");
            phone.Tap("Lock now");
            Assert.False(phone.Shows("Family reunion"));
            phone.Type("Password", "new one");
            phone.Tap("Unlock");
            await phone.Until(() => phone.Shows("Family reunion"));
            phone.OpenPanel();
            phone.Tap("Change or remove password");
            phone.Tap("Apply");
            phone.Tap("Remove");
            await phone.Until(() => phone.Shows("no longer encrypted"));
            Assert.False(EventStore.ActiveIsEncrypted());
            Assert.True(phone.Shows("Family reunion"));
        }, () => Phone.Calendar("Family", null, Phone.At(13, 9, "Family reunion")));

        // Google Play makes the files that it installs, so its copy names none and About has no sum to show.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public Task AboutHasTheSentenceTheLinksAndTheFactsOfTheApk(bool fromPlay) => Phone.Run(async phone =>
        {
            string certificate = string.Concat(Enumerable.Repeat("AABBCCDD", 4)), end = string.Concat(Enumerable.Repeat("11223344", 4));
            phone.Host.Signed = ("CN=Test", certificate + end);
            phone.Host.App = fromPlay ? null : EventStore.ActivePath;
            phone.OpenPanel();
            phone.Tap("About Killendar");
            foreach (string link in new[] { "Killer Tools", "killendar.net", "github.com/SteveTheKiller/Killendar" }) phone.Find(link);
            phone.Find("Privacy policy");   // Google Play takes no app without a link to its privacy policy inside it
            string sum = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Phone.Bytes()));
            if (!fromPlay) await phone.Until(() => phone.Shows(sum[..32] + "\n" + sum[32..]));   // two lines of the same length
            foreach (string fact in new[] { "2.0.0", "CN=Test", certificate + "\n" + end }) Assert.True(phone.Shows(fact), fact);
            Assert.Equal(!fromPlay, phone.Shows("SHA-256"));
            // Under the last line comes the edge of the card, whichever line that is.
            string last = fromPlay ? end : sum[32..];
            var line = phone.App.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text?.EndsWith(last, StringComparison.Ordinal) == true);
            var card = line.GetVisualAncestors().OfType<Border>().First(b => b.BorderThickness.Bottom > 0);
            Assert.InRange(card.Bounds.Height - line.TranslatePoint(new(0, line.Bounds.Height), card)!.Value.Y, 12, 14);
            phone.Picture(fromPlay ? "about-play" : "about");
        }, () => Phone.Calendar("Family", null));
    }
}

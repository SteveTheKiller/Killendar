using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using KillerFamily.Sync;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>
    /// Somebody turns sync on and off on the phone, and their PC comes in or lets it in. Everything on the phone is done with a
    /// finger, and the two meet in a real folder.
    /// </summary>
    public sealed partial class SyncPageTests
    {
        private const string Pc = SecondDevice.Name, Me = "Pixel 8a";

        private static CalendarEvent Dentist() => Phone.At(13, 15, "Dentist");
        private static void Family() => Phone.Calendar("Family", null, Dentist());
        internal static void Locked() => Phone.Calendar("Family", "kitchen sink", Dentist());

        private static string[] Titles(Phone phone) => [.. phone.App.Store.Events.OrderBy(e => e.Start).Select(e => e.Title)];
        private static CalendarEvent One(Phone phone, string title) => phone.App.Store.Events.Single(e => e.Title == title);

        /// <summary>The phone's calendar doesn't sync yet, and there is a way to sync it.</summary>
        internal static Task Run(Func<Phone, SecondDevice, Task> test, Action? prepare = null, double width = 360, double height = 720, bool server = false)
        {
            SecondDevice? second = null;
            SyncingPage.Beat = TimeSpan.FromSeconds(0.2);
            return Phone.Run(async phone =>
            {
                using var pc = second!;
                await test(phone, pc);
                Assert.Empty(phone.Host.Problems);
                Assert.Null(phone.App.Sync?.Host.Problem);
            }, () => { (prepare ?? Family)(); second = new SecondDevice(server); }, width, height, sync: () => second!.Here);
        }

        internal static async Task Unlock(Phone phone)
        {
            phone.Type("Password", "kitchen sink");
            phone.Tap("Unlock");
            await phone.Until(() => phone.App.Store.IsOpen && phone.App.Front == null);
        }

        private static async Task Open(Phone phone)
        {
            await phone.Until(() => phone.App.Sync!.Host.IsOff);
            phone.OpenPanel();
            phone.Tap("App Settings");
            phone.Tap("Sync is off.");
        }

        private static SyncingPage? Page(Phone phone) => phone.App.GetVisualDescendants().OfType<SyncingPage>().SingleOrDefault();
        private static IEnumerable<TextBlock> Read(Phone phone) => Page(phone)?.GetVisualDescendants().OfType<TextBlock>().Where(t => t is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true }) ?? [];

        /// <summary>Waits until the page says something. Nothing on it may be a key that has no text.</summary>
        private static async Task See(Phone phone, string text)
        {
            // The settings behind it say how it stands too, and a page that's busy has nothing that works.
            await phone.Until(() => Read(phone).Any(t => t.Text?.Contains(text, StringComparison.Ordinal) == true) && !phone.Shows("One moment"));
            Assert.DoesNotContain(phone.Texts(), t => t.Contains("Sync_", StringComparison.Ordinal) || t.Contains("{0}", StringComparison.Ordinal));
        }

        [GeneratedRegex("^([0-9A-Z]{4}-){6}[0-9A-Z]{4}$")]
        private static partial Regex AnyCode();
        private static string Code(Phone phone) => Assert.Single(phone.Texts(), t => AnyCode().IsMatch(t));

        private static async Task TurnOn(Phone phone)
        {
            await Open(phone);
            await See(phone, "The same on all your devices");
            phone.Tap("Turn on");
            await See(phone, "Works once, until");
        }

        /// <summary>The PC comes in with the code that the phone shows, and somebody says yes on the phone.</summary>
        private static async Task LetIn(Phone phone, SecondDevice second)
        {
            await second.Desk.Enter(Code(phone));
            Assert.Equal(SyncPage.Card, second.Desk.Page);
            Assert.Equal((Me, "Family"), (second.Desk.Card!.Device, second.Desk.Card.Name));
            await second.Desk.Join();
            await See(phone, "Add " + Pc + "?");
            phone.Tap("Add");
        }

        private static async Task SaveCode(Phone phone)
        {
            await See(phone, "Save your recovery code");
            phone.Tap("I've saved it");
            await See(phone, "Up to date.");
        }

        [Fact]
        public Task FromTheSettingsToAPcAndTheRecoveryCode() => Run(async (phone, second) =>
        {
            await TurnOn(phone);
            Assert.True(phone.Host.IsAwake);   // a phone that turns itself off would lock, and the code would be gone
            phone.Picture("sync-invite");
            Assert.Single(Page(phone)!.GetVisualDescendants().OfType<Image>(), i => i.Width == 53);   // the app's icon in the code
            await LetIn(phone, second);
            await See(phone, Pc + " was added.");
            Assert.Matches(AnyCode(), Code(phone));
            Assert.False(phone.Host.IsAwake);
            phone.Picture("sync-code");
            await SaveCode(phone);
            await phone.Until(() => phone.Shows(Me) && phone.Shows(Pc) && phone.Shows("This device"));
            await phone.Until(() => second.Titles.SequenceEqual(["Dentist"]));
            phone.Picture("sync-status");

            // What arrives is shown behind the page. It doesn't wait until somebody closes it.
            second.Store.Add(Phone.At(13, 17, "From the PC"));
            await phone.Until(() => phone.Shows("From the PC"));
            Assert.True(phone.App.Back());   // the page
            Assert.IsType<SettingsPage>(phone.App.Front);
            await phone.Until(() => phone.Shows("Up to date."));
            second.Pull(isOut: true);
            phone.App.Sync!.Host.Hurry();
            await phone.Until(() => phone.Shows("The sync folder can't be reached."));   // the settings say it while they're open
            second.Pull(isOut: false);
        });

        /// <summary>The phone turns it on, the PC comes in, and the phone's calendar is in front again.</summary>
        internal static async Task Together(Phone phone, SecondDevice second)
        {
            await TurnOn(phone);
            await LetIn(phone, second);
            await SaveCode(phone);
            await phone.Until(() => second.Titles.SequenceEqual(Titles(phone)) && phone.App.Sync!.Host.Loop?.Status is { ToSend: 0, ToShow: 0 });
            phone.App.CloseAll();
            phone.App.ClosePanel(atOnce: true);
            phone.Settle();
        }

        /// <summary>The PC turns it on, and somebody types its code into the phone.</summary>
        private static async Task ComeIn(Phone phone, SecondDevice second)
        {
            await second.Desk.TurnOn();
            await phone.Until(() => second.Desk.Invitation != null);
            if (!Read(phone).Any(t => t.Text == "Code")) phone.Tap("Enter a code");   // a new phone is there already
            await See(phone, "Another device shows one");
            phone.Type("Code", second.Desk.Invitation!.Code.ToString());
            phone.Tap("Next");
            await See(phone, "Join " + Pc + "?");
        }

        /// <summary>The phone was let in, both have something, and nobody has answered yet whether to join that.</summary>
        internal static async Task Asked(Phone phone, SecondDevice second)
        {
            await Open(phone);
            await ComeIn(phone, second);
            phone.Tap("Join");
            await SaysYes(phone, second);
            await See(phone, "Join them?");
        }

        private static async Task SaysYes(Phone phone, SecondDevice second)
        {
            await phone.Until(() => second.Desk.Page == SyncPage.Guest);
            await second.Desk.LetIn();
        }

        /// <summary>What a screen reader finds under a name that begins like this, such as a row of the calendar.</summary>
        private static Button Starting(Phone phone, string name) => phone.App.GetVisualDescendants().OfType<Button>()
            .Last(b => b.IsEffectivelyVisible && AutomationProperties.GetName(b)?.StartsWith(name, StringComparison.Ordinal) == true);

        private static string Field(Phone phone, string name) => phone.App.GetVisualDescendants().OfType<TextBox>().Single(b => AutomationProperties.GetName(b) == name).Text ?? "";

        [Fact]
        public Task WithoutAWayThereIsNothingAboutIt() => Phone.Run(phone =>
        {
            Assert.Null(phone.App.Sync);
            phone.OpenPanel();
            Assert.DoesNotContain(phone.App.Side.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && AutomationProperties.GetName(b)?.StartsWith("Sync", StringComparison.Ordinal) == true);
            phone.Tap("App Settings");
            Assert.DoesNotContain(phone.Texts(), t => t.Contains("Sync", StringComparison.Ordinal));
        }, Family);

        /// <summary>As long as nobody turns it on, the app looks for no way to anywhere.</summary>
        [Fact]
        public Task NothingLeavesThePhoneBeforeSomebodyTurnsItOn() => Run(async (phone, second) =>
        {
            await Open(phone);
            await See(phone, "The same on all your devices");
            phone.App.CloseAll();
            phone.App.Store.Add(Phone.At(14, 9, "School"));
            phone.App.Left();
            phone.App.Returned();
            phone.App.Lock();
            await Task.Delay(500);
            phone.Settle();
            Assert.Equal(0, second.Asked);
            Assert.Null(phone.App.SyncSign());
        });

        [Fact]
        public Task ANewPhoneGetsEverythingWithTheCode() => Run(async (phone, second) =>
        {
            second.Store.Add(Phone.At(13, 15, "Dentist", place: "Room 2"));
            phone.Picture("sync-first-run");
            phone.Tap("Sync with another device");
            await phone.Until(() => Page(phone) != null && phone.App.Sync!.Host.IsOff);
            await ComeIn(phone, second);
            Assert.True(phone.Shows("Work, appointments: 1"));
            phone.Picture("sync-card");

            // The card is still there after the password that it recommends.
            phone.Tap("Encrypt this Killendar");
            phone.Type("Password", "kitchen sink");
            phone.Type("Confirm password", "kitchen sink");
            phone.Tap("Encrypt");
            await phone.Until(() => phone.App.Store.HasPassword && phone.App.Front is SyncingPage && !phone.App.IsWorking);
            await See(phone, "Join " + Pc + "?");
            Assert.False(phone.Shows("Encrypt this Killendar"));

            phone.Tap("Join");
            await SaysYes(phone, second);
            await See(phone, "Up to date.");
            await phone.Until(() => Titles(phone).SequenceEqual(["Dentist"]));
            Assert.Equal("Room 2", One(phone, "Dentist").Location);
            Assert.True(phone.App.Back());
            Assert.True(phone.Shows("Dentist"));
        }, () => { });

        /// <summary>What arrives draws the calendar again, and would take away what the finger is on.</summary>
        [Fact]
        public Task WhatAFingerIsOnStaysUntilItIsUp() => Run(async (phone, second) =>
        {
            await Together(phone, second);
            var row = Starting(phone, "Dentist");
            var at = phone.Middle(row);
            var finger = phone.Window.TouchBegin(at);
            second.Store.Add(Phone.At(13, 9, "From the PC"));
            await phone.Until(() => second.Status is { ToSend: 0 });
            await Task.Delay(700);
            phone.Settle();
            Assert.Same(row, Starting(phone, "Dentist"));
            phone.Window.TouchEnd(finger, at);
            phone.Settle();
            Assert.Equal("Dentist", Assert.IsType<EditorPage>(phone.App.Front).Draft.Title);   // the tap did what it was for
            await phone.Until(() => phone.App.Store.Events.Count == 2);
        });

        [Fact]
        public Task AnOpenAppointmentThatNobodyTouchedShowsWhatIsTrueNow() => Run(async (phone, second) =>
        {
            await Together(phone, second);
            var id = One(phone, "Dentist").Id;
            phone.Tap(Starting(phone, "Dentist"));
            var page = Assert.IsType<EditorPage>(phone.App.Front);
            page.ScrolledTo = 120;
            phone.Settle();
            second.Store.Add(Phone.At(20, 9, "School"));
            await phone.Until(() => phone.App.Store.Events.Count == 2);
            Assert.Same(page, phone.App.Front);   // it has nothing to do with this one
            second.Change(id, e => e.Location = "Room 2");
            await phone.Until(() => Field(phone, "LOCATION") == "Room 2");
            Assert.Equal(120, Assert.IsType<EditorPage>(phone.App.Front).ScrolledTo);
            Assert.False(((EditorPage)phone.App.Front!).Draft.HasChanges);
            second.Store.Delete(id);
            await phone.Until(() => phone.App.Front == null);
            Assert.True(phone.Shows("Deleted Dentist"));
        });

        [Fact]
        public Task WhatSomebodyIsTypingWaitsForThemAndBothAreKept() => Run(async (phone, second) =>
        {
            await Together(phone, second);
            var id = One(phone, "Dentist").Id;
            phone.Tap(Starting(phone, "Dentist"));
            phone.Type("TITLE", "Dentist, bring the x-ray");
            second.Change(id, e => e.Title = "Dentist, at noon");
            await phone.Until(() => phone.App.Sync!.Host.Loop?.Status?.ToShow == 1);
            Assert.Equal("Dentist, bring the x-ray", Field(phone, "TITLE"));
            Assert.Equal(["Dentist"], Titles(phone));
            phone.Tap("Save");
            await phone.Until(() => Titles(phone).Length == 2 && second.Titles.Order().SequenceEqual(Titles(phone).Order()));
            Assert.Contains(Titles(phone), t => t.StartsWith("Dentist, bring the x-ray", StringComparison.Ordinal));
            Assert.Contains(Titles(phone), t => t.StartsWith("Dentist, at noon", StringComparison.Ordinal));
        });

        /// <summary>The lock closed the page, and what was typed comes back with the password. It counts as open until then.</summary>
        [Fact]
        public Task WhatWasBeingTypedWhenItLockedWaitsToo() => Run(async (phone, second) =>
        {
            await Unlock(phone);
            await Together(phone, second);
            var id = One(phone, "Dentist").Id;
            phone.Tap(Starting(phone, "Dentist"));
            phone.Type("TITLE", "Dentist, bring the x-ray");
            phone.App.ScreenLocked();
            phone.Settle();
            second.Change(id, e => e.Title = "Dentist, at noon");
            await phone.Until(() => phone.Shows("New changes: 1. Unlock to see them."));
            phone.Picture("sync-locked");
            phone.App.Returned();
            phone.Type("Password", "kitchen sink");
            phone.Tap("Unlock");
            await phone.Until(() => phone.App.Front is EditorPage && phone.App.Sync!.Host.Loop?.Status?.ToShow == 1);
            Assert.Equal("Dentist, bring the x-ray", Field(phone, "TITLE"));
            Assert.True(phone.App.Back());
            phone.Settle();
            phone.Tap("Discard");
            await phone.Until(() => Titles(phone).SequenceEqual(["Dentist, at noon"]) && phone.Shows("Dentist, at noon"));
        }, Locked);

        /// <summary>Somebody reads further down the list while things arrive.</summary>
        [Fact]
        public Task WhoeverIsReadingStaysWhereTheyAre() => Run(async (phone, second) =>
        {
            await Together(phone, second);
            foreach (var kind in new[] { ViewKind.Agenda, ViewKind.Month })
            {
                phone.App.Calendar.Show(kind);
                phone.Settle();
                var scroll = phone.App.Calendar.GetVisualDescendants().OfType<ScrollViewer>().Last(s => s.Extent.Height > s.Viewport.Height + 60);
                scroll.Offset = new(0, 60);
                phone.Settle();
                second.Store.Add(Phone.At(13, 20, "From the PC, " + kind));
                await phone.Until(() => phone.App.Store.Events.Any(e => e.Title.EndsWith(kind.ToString(), StringComparison.Ordinal)));
                scroll = phone.App.Calendar.GetVisualDescendants().OfType<ScrollViewer>().Last(s => s.Extent.Height > s.Viewport.Height + 60);
                Assert.Equal(60, scroll.Offset.Y);
                Assert.True(phone.Shows("From the PC, " + kind));
            }
        }, () => Phone.Calendar("Family", null, [.. Enumerable.Range(1, 19).Select(h => Phone.At(13, h, "Lesson " + h, 30))]));

        [Fact]
        public Task ALockedPhoneShowsTheRecoveryCodeAgain() => Run(async (phone, _) =>
        {
            await Unlock(phone);
            await TurnOn(phone);
            phone.App.Lock();
            phone.Settle();
            Assert.IsType<UnlockPage>(phone.App.Front);
            Assert.Null(Page(phone));
            Assert.False(phone.Host.IsAwake);
            await Unlock(phone);
            await phone.Until(() => phone.App.SyncSign() != null);
            phone.OpenPanel();
            phone.Picture("sync-sign");
            phone.Tap(Starting(phone, "Sync. "));
            await SaveCode(phone);
        }, Locked);

        /// <summary>The page to keep goes into a file that somebody picks. The system's window for that covers the app, and an app that
        /// locks at once must not lock then, or the code is gone.</summary>
        [Fact]
        public Task TheRecoveryCodeGoesIntoAFile() => Run(async (phone, second) =>
        {
            Options.Set(LockRules.AfterMinutes, 0);
            await Unlock(phone);
            await TurnOn(phone);
            await LetIn(phone, second);
            await See(phone, "Save your recovery code");
            string code = Code(phone), name = "";
            using var file = new MemoryStream();
            phone.Host.Picks = suggested => { name = suggested; phone.App.Left(); phone.App.Returned(); return file; };
            phone.Tap("Save");
            await See(phone, "Saved.");
            Assert.Equal("Killendar, Sync recovery code.html", name);
            Assert.Contains(code, System.Text.Encoding.UTF8.GetString(file.ToArray()), StringComparison.Ordinal);
            phone.Host.Picks = _ => throw new IOException("The disk is full.");
            phone.Tap("Save");
            await See(phone, "That didn't work. The disk is full.");
            Assert.Single(phone.Host.Problems);
            phone.Host.Problems.Clear();
            phone.Host.Picks = _ => null;
            phone.App.Left();
            phone.Settle();
            Assert.IsType<UnlockPage>(phone.App.Front);   // without a picker the rule is still the rule
        }, Locked);

        [Fact]
        public Task WhoeverIsRefusedCanTryAgain() => Run(async (phone, second) =>
        {
            await Open(phone);
            await ComeIn(phone, second);
            phone.Tap("Join");
            await See(phone, "Waiting for a yes on the other device.");

            // Nobody has to wait in front of it.
            Assert.True(phone.App.Back());
            await phone.Until(() => Page(phone) == null && phone.Shows("Waiting for a yes on the other device."));   // the line in the settings
            await phone.Until(() => second.Desk.Page == SyncPage.Guest);
            phone.Tap("Waiting for a yes on the other device.");
            await See(phone, "Waiting for a yes on the other device.");
            await second.Desk.SayNo();
            await See(phone, "The other device said no.");
            Assert.True(phone.Shows("Enter a code"));
        });

        [Fact]
        public Task TwoThatBothHaveSomethingAreJoinedAfterAQuestion() => Run(async (phone, second) =>
        {
            second.Store.Add(Phone.At(14, 9, "School"));
            await Open(phone);
            await ComeIn(phone, second);
            phone.Tap("Join");
            await SaysYes(phone, second);
            await See(phone, "There are appointments here and on the other devices.");
            await See(phone, "Join them?");
            Assert.True(phone.Shows("Only here: 1") && phone.Shows("Only on the others: 1"));
            phone.Picture("sync-join");
            phone.Tap("Join them");
            await See(phone, "Up to date.");
            await phone.Until(() => Titles(phone).SequenceEqual(["Dentist", "School"]) && second.Titles.SequenceEqual(["Dentist", "School"]));

            // The backup from right before is in the app's own folder, and comes back as a calendar beside this one.
            phone.Tap("Backups");
            phone.Tap("Restore a backup");
            phone.Tap(EventStore.ListBackupsFor(EventStore.ActivePath).Select(b => Path.GetFileName(b.Path)).Max()!);
            await phone.Until(() => EventStore.ListKillendars().Count == 2);
            Assert.Equal("Family.kcal", EventStore.ActiveFile);
        });

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task ManyDeletionsWaitForAnAnswer(bool deletes) => Run(async (phone, second) =>
        {
            await Together(phone, second);
            foreach (var one in second.Store.Events.Skip(5).ToArray()) second.Store.Delete(one.Id);
            phone.OpenPanel();
            phone.Tap(Starting(phone, "Sync. "));
            await See(phone, "Many appointments would disappear here");
            Assert.Equal(30, Titles(phone).Length);
            phone.Tap("Decide");
            await See(phone, "Delete them here too?");
            Assert.True(phone.Shows("(25/30)") && phone.Shows(Pc));
            phone.Picture("sync-vanished");
            phone.Tap(deletes ? "Delete here too" : "Bring them back everywhere");
            await See(phone, "Up to date.");
            await phone.Until(() => Titles(phone).Length == (deletes ? 5 : 30) && second.Titles.Count == (deletes ? 5 : 30));
        }, () => Phone.Calendar("Family", null, [.. Enumerable.Range(1, 30).Select(d => Phone.At(d, 9, "Day " + d))]));

        [Fact]
        public Task ADeviceIsLockedOutAndSyncIsTurnedOff() => Run(async (phone, second) =>
        {
            await Together(phone, second);
            phone.OpenPanel();
            phone.Tap(Starting(phone, "Sync. "));
            await See(phone, "Up to date.");
            phone.Tap("Remove, " + Pc);
            await See(phone, "Lock out " + Pc + "?");
            phone.Picture("sync-lock-out");
            phone.Tap("Lock out");
            await phone.Until(() => second.Status is { State: SyncState.Removed } && !phone.Shows(Pc));
            Assert.Equal(["Dentist"], second.Titles);
            phone.Tap("Turn off");
            await See(phone, "Turn off sync here?");
            phone.Tap("Turn off");
            await See(phone, "The same on all your devices");
            phone.App.CloseAll();
            phone.Settle();
            Assert.Null(phone.App.SyncSign());
            Assert.Equal(["Dentist"], Titles(phone));
        });

        /// <summary>Nobody can tell whether the answer was lost or the code, so the page doesn't say anymore that it counts only later.</summary>
        [Fact]
        public Task ANewCodeMayCountWithoutAnAnswer() => Run(async (phone, second) =>
        {
            await Together(phone, second);
            SyncingPage.Show(phone.App);
            await See(phone, "Up to date.");
            phone.Tap("New recovery code");
            phone.Tap("Next");
            await See(phone, "It only counts once you say that you've saved it.");
            string code = Code(phone);
            second.Refuses = SyncProblem.Unreachable;
            phone.Tap("I've saved it");
            await See(phone, "This code may count already. Keep it, even if you go back now.");
            Assert.False(phone.Shows("It only counts once"));
            Assert.Equal(code, Code(phone));
            phone.Picture("sync-may-count");
            second.Refuses = null;
            phone.Tap("I've saved it");
            await See(phone, "Up to date.");
        });

        [Fact]
        public Task LostKeysHaveAWayBackIn() => Run(async (phone, second) =>
        {
            await Together(phone, second);
            phone.Gone();
            second.IsVaultClosed = true;
            phone.Back();
            await phone.Until(() => phone.App.Sync!.Host.Problem != null);
            SyncingPage.Show(phone.App);
            await See(phone, "If the keys are gone for good, enter a code from another device or your recovery code.");
            Assert.False(phone.Shows("Turn on"));
            phone.Picture("sync-keys-gone");
            phone.Tap("Enter a code");
            await See(phone, "Another device shows one");
            Assert.True(phone.App.Back());
            second.IsVaultClosed = false;
            phone.Tap("Try again");
            await See(phone, "Up to date.");
        });

        /// <summary>The button can be so far down that the top of the page is off the screen.</summary>
        [Fact]
        public Task WhatATapCameToIsInSight() => Run(async (phone, _) =>
        {
            await phone.Until(() => phone.App.Sync!.Host.IsOff);
            SyncingPage.Show(phone.App);
            phone.Settle();
            phone.Tap("Enter a code");
            await See(phone, "Another device shows one");
            phone.Type("Code", "3KF7-77");
            foreach (int time in Enumerable.Range(1, 2))
            {
                phone.Tap("Next");
                await See(phone, "That isn't a complete code.");
                var says = Read(phone).First(t => t.Text!.StartsWith("That isn't", StringComparison.Ordinal));
                Assert.InRange(phone.Middle(says).Y, 56, 360);
                Assert.True(time > 0);
            }
            phone.Picture("sync-enter-low");
        }, width: 780, height: 360);

        /// <summary>The whole way in some other languages and themes. Every text is there, and none goes past the edge.</summary>
        [Theory]
        [InlineData("Ar", "Light", 360, 720)]
        [InlineData("De", "98SE", 360, 720)]
        [InlineData("HuHU", "TrashPolka", 360, 720)]
        [InlineData("FaIR", "Dark", 780, 360)]
        public Task ItFitsInOtherLanguagesToo(string language, string theme, double width, double height) => Run(async (phone, second) =>
        {
            string W(string name) => phone.App.Kit.W.Whole("Str_Sync_" + name);
            async Task Look(string says, string name)
            {
                string start = W(says).Split('{')[0].Trim();
                await phone.Until(() => Read(phone).Any(t => t.Text!.Contains(start, StringComparison.Ordinal)) && !phone.Shows(W("Busy")));
                phone.Picture($"sync-{language}-{width}-{name}");
                var page = Page(phone)!;
                foreach (var text in Read(phone))
                {
                    double x = text.TranslatePoint(default, page)!.Value.X, y = text.TranslatePoint(new(text.Bounds.Width, 0), page)!.Value.X;
                    Assert.True(Math.Min(x, y) >= 0 && Math.Max(x, y) <= page.Bounds.Width, text.Text);
                    Assert.True(text.DesiredSize.Width <= text.Bounds.Width + text.Margin.Left + text.Margin.Right + 1, "cut off: " + text.Text);
                }
            }
            Assert.Equal(language, phone.App.Kit.W.Language);
            await phone.Until(() => phone.App.Sync!.Host.IsOff);
            SyncingPage.Show(phone.App);
            phone.Settle();
            await Look("OffHead", "off");
            phone.Tap(W("TurnOn"));
            await Look("InviteHead", "invite");
            await second.Desk.Enter(Code(phone));
            await second.Desk.Join();
            await Look("GuestText", "guest");
            phone.Tap(phone.App.Kit.W["Btn_Add"]);
            await Look("CodeText", "code");
            phone.Tap(W("CodeSaved"));
            await Look("UpToDate", "status");
            phone.Tap(Starting(phone, W("RemoveDevice")));
            await Look("RemoveText", "remove");
        }, () => { Family(); Settings.Set("Locale", language); Settings.Set("Theme", theme); }, width, height);

        // ---- The phone's camera reads the code and opens the app with it ----

        private static async Task<string> Link(Phone phone, SecondDevice second)
        {
            await second.Desk.TurnOn();
            await phone.Until(() => second.Desk.Invitation != null);
            return second.Desk.LinkOf(second.Desk.Invitation!.Code);
        }

        [Fact]
        public Task TheCameraShowsTheCardAndJoinsNothing() => Run(async (phone, second) =>
        {
            string link = await Link(phone, second);
            Assert.StartsWith("https://killendar.net/join#", link, StringComparison.Ordinal);
            await phone.Until(() => phone.App.Sync!.Host.IsOff);
            phone.App.OpenLink(link);
            await See(phone, "Join " + Pc + "?");
            await Task.Delay(300);
            phone.Settle();
            Assert.Equal(SyncPage.Invite, second.Desk.Page);
            phone.Tap("Join");
            await SaysYes(phone, second);
            await See(phone, "Join them?");
            phone.Tap("Join them");
            await See(phone, "Up to date.");
        });

        [Fact]
        public Task ANewPhoneNeedsOnlyTheCamera() => Run(async (phone, second) =>
        {
            second.Store.Add(Phone.At(13, 15, "Dentist"));
            phone.App.OpenLink(await Link(phone, second));
            await See(phone, "Work, appointments: 1");
            phone.Tap("Join");
            await SaysYes(phone, second);
            await phone.Until(() => Titles(phone).SequenceEqual(["Dentist"]));
        }, () => { });

        [Fact]
        public Task TheLinkWaitsForThePasswordAndForItsTime() => Run(async (phone, second) =>
        {
            string link = await Link(phone, second);
            phone.App.OpenLink(link);
            phone.Settle();
            await Task.Delay(300);
            Assert.Null(Page(phone));
            await Unlocked(phone);
            await See(phone, "Join " + Pc + "?");

            // Nobody remembers a code from an hour ago, and it doesn't work anymore.
            phone.App.Lock();
            phone.App.OpenLink(link);
            phone.Settle();
            phone.Now += TimeSpan.FromHours(1);
            await Unlocked(phone);
            await phone.Until(() => phone.App.Sync!.Host.IsOff);
            await Task.Delay(300);
            phone.Settle();
            Assert.Null(Page(phone));
        }, Locked);

        private static Task Unlocked(Phone phone)
        {
            phone.Type("Password", "kitchen sink");
            phone.Tap("Unlock");
            return phone.Until(() => phone.App.Store.IsOpen && phone.App.Front is not UnlockPage);
        }

        /// <summary>One Killendar can't be in sync with two different ones, so the other one gets its own.</summary>
        [Fact]
        public Task WhatSyncsAlreadyStaysAsItIs() => Run(async (phone, second) =>
        {
            await Together(phone, second);
            await second.Desk.Invite();
            await phone.Until(() => second.Desk.Invitation != null);
            string link = second.Desk.LinkOf(second.Desk.Invitation!.Code);
            phone.App.OpenLink(link);
            await phone.Until(() => phone.Shows("This Killendar syncs already."));
            phone.Picture("sync-second");
            phone.Tap("Cancel");
            Assert.Single(EventStore.ListKillendars());
            Assert.NotNull(phone.App.Sync!.Host.Loop);

            phone.App.OpenLink(link);
            await phone.Until(() => phone.Shows("This Killendar syncs already."));
            phone.Tap("Continue");
            await See(phone, "Join " + Pc + "?");
            Assert.Equal(2, EventStore.ListKillendars().Count);
            Assert.Empty(Titles(phone));
            Assert.Equal("Killendar.kcal", EventStore.ActiveFile);
        });

        /// <summary>Any website can make a link. One with a recovery code in it must not bring in somebody else's appointments without a question.</summary>
        [Theory]
        [InlineData("https://killendar.net/join")]
        [InlineData("https://killendar.net/join#")]
        [InlineData("https://killendar.net/join#ABCD-EFGH")]
        [InlineData(null)]
        public Task OnlyAnotherDevicesCodeCounts(string? link) => Run(async (phone, second) =>
        {
            await phone.Until(() => phone.App.Sync!.Host.IsOff);
            phone.App.OpenLink(link ?? "https://killendar.net/join#" + SyncCode.Make(SyncCodeKind.Recovery));
            await See(phone, "That isn't a complete code.");
            Assert.Equal("", Field(phone, "Code"));
            Assert.Equal(0, second.Asked);
        });

        /// <summary>.NET always says yes on Android, so the phone itself is asked. What waits goes out as soon as it has a network again.</summary>
        [Fact]
        public Task ItKnowsWhetherThereIsANetwork() => Run(async (phone, second) =>
        {
            await Together(phone, second);
            var sync = phone.App.Sync!.Host;
            Assert.True(sync.IsOnline());
            second.Pull(isOut: true);
            phone.Host.Network!(false);
            Assert.False(sync.IsOnline());
            phone.App.Store.Add(Phone.At(15, 9, "From the phone"));
            await phone.Until(() => phone.App.SyncSign()?.Text.StartsWith("The sync folder can't be reached.", StringComparison.Ordinal) == true);
            bool waits = false;
            sync.Loop!.Pause = (_, stop) => { waits = true; return Task.Delay(Timeout.Infinite, stop); };   // only somebody who's in a hurry ends this one
            await phone.Until(() => waits);
            second.Pull(isOut: false);
            await Task.Delay(300);
            Assert.DoesNotContain("From the phone", second.Titles);
            phone.Host.Network!(true);
            await phone.Until(() => second.Titles.Contains("From the phone"));
        });

        /// <summary>Both have a calendar together, and the PC offers the phone its Band. The phone's sync page is open and asks.</summary>
        private static async Task Offered(Phone phone, SecondDevice second)
        {
            await Together(phone, second);
            await Task.Delay(3000);   // the PC hears the phone's keys for later, and nothing says when it has
            second.Turn("Band");
            second.Store.Add(Phone.At(13, 19, "Gig"));
            await second.Desk.TurnOn();
            await second.Desk.Offer(Assert.Single(second.Desk.Known));
            await phone.Until(() => second.Servers.Count == 2 && second.Servers[1].Devices == 2);   // it's let in before it's asked
            await second.Sends();
            second.Turn(SecondDevice.Title);
            await phone.Until(() => phone.App.Sync!.Host.Say().More.Any(l => l.Act == SyncAct.Offer));
            SyncingPage.Show(phone.App);
            await See(phone, Pc + " wants to add Band to this device.");
        }

        [Fact]
        public Task ThePcOffersASecondCalendar() => Run(async (phone, second) =>
        {
            await Offered(phone, second);
            phone.Picture("sync-offer");
            phone.Tap("Decide");
            await See(phone, "Add Band to this device?");
            await See(phone, "From " + Pc + ", appointments: 1");
            phone.Picture("sync-offered");
            Assert.Equal(["Family.kcal"], EventStore.ListKillendars());
            Assert.True(phone.App.Back());   // not now
            await See(phone, Pc + " wants to add Band to this device.");
            phone.Tap("Decide");
            await See(phone, "Add Band to this device?");
            phone.Tap("Add");
            await See(phone, "no password");
            await phone.Until(() => Titles(phone).SequenceEqual(["Gig"]));
            Assert.Equal("Band.kcal", EventStore.ActiveFile);
            Assert.Equal(["Band.kcal", "Family.kcal"], EventStore.ListKillendars());
            phone.Picture("sync-offer-taken");
            await phone.Until(() => second.Servers.Count == 2 && second.Servers.All(s => s.Devices == 2));
            phone.Tap("Encrypt this Killendar");
            await phone.Until(() => phone.App.Front is PasswordPage);
        }, server: true);

        [Fact]
        public Task ANoToTheSecondCalendarLeavesNothingHere() => Run(async (phone, second) =>
        {
            await Offered(phone, second);
            phone.Tap("Decide");
            await See(phone, "Add Band to this device?");
            phone.Tap("No");
            await phone.Until(() => phone.Shows("Up to date.") && !phone.Shows("One moment") && !phone.Shows("wants to add Band"));
            await phone.Until(() => second.Servers[1].Devices == 1 && second.Servers[0].Devices == 2);
            Assert.Equal(["Family.kcal"], EventStore.ListKillendars());
            Assert.Equal(["Dentist"], Titles(phone));
        }, server: true);

        /// <summary>One window goes and the next one opens in the same process, as when a phone changes its language.</summary>
        [Fact]
        public Task TheNextWindowGoesOnWithIt() => Run(async (phone, second) =>
        {
            await Unlock(phone);
            await Together(phone, second);
            phone.App.Lock();
            phone.Again();
            await Unlock(phone);
            second.Store.Add(Phone.At(13, 17, "From the PC"));
            await phone.Until(() => phone.Shows("From the PC"));
        }, Locked);
    }
}

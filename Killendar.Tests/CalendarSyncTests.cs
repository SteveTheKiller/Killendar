using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KillerFamily.Sync;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>
    /// Computers with a real calendar file each, as the app runs them: one thread for the window and the calendar, sync on others,
    /// and a real folder between them. Only the pauses are shorter. Nothing here has a window or a network.
    /// </summary>
    public sealed class CalendarSyncTests : IDisposable
    {
        private readonly string _root = Path.Combine(TestScratch.Root, "live-" + Guid.NewGuid().ToString("N"));
        private readonly List<Pc> _all = [];

        private Pc Add(string name, string? password = null, Action<EventStore>? before = null)
        {
            var pc = new Pc(_root, name, password, before);
            _all.Add(pc);
            return pc;
        }

        public void Dispose()
        {
            foreach (var pc in _all) pc.Dispose();
            Directory.Delete(_root, true);
        }

        /// <summary>The thread that an app has for its window.</summary>
        private sealed class Window : SynchronizationContext, IDisposable
        {
            private readonly BlockingCollection<Action> _todo = [];
            internal Window() => new Thread(() => { SetSynchronizationContext(this); foreach (var a in _todo.GetConsumingEnumerable()) a(); }) { IsBackground = true }.Start();
            public override void Post(SendOrPostCallback d, object? state) { try { _todo.Add(() => d(state)); } catch (InvalidOperationException) { } }
            internal Task Do(Func<Task> work)
            {
                var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                Post(async _ => { try { await work(); done.SetResult(true); } catch (Exception ex) { done.SetException(ex); } }, null);
                return done.Task;
            }
            internal T Ask<T>(Func<T> what) { T said = default!; Do(() => { said = what(); return Task.CompletedTask; }).GetAwaiter().GetResult(); return said; }
            public void Dispose() => _todo.CompleteAdding();
        }

        private sealed class Pc : IDisposable
        {
            internal readonly Window Window = new(); internal readonly EventStore Store = new(); internal readonly CalendarSync Sync; internal readonly SyncDesk Desk; internal readonly string File;
            internal readonly HashSet<Guid> Edited = []; internal int Asked;
            private readonly string? _password; private readonly System.Timers.Timer _tick = new(150); private readonly SyncedCalendars.Secrets _secrets = new();

            internal Pc(string root, string name, string? password, Action<EventStore>? before)
            {
                _password = password; File = Path.Combine(root, name, "Work.kcal"); string shared = Path.Combine(root, "shared");
                var means = new SyncMeans(_secrets, door => { Interlocked.Increment(ref Asked); return [new SyncFolder(new SyncDisk(shared), door.Copy, door.Device) { Pause = TimeSpan.FromMilliseconds(100) }]; },
                    _ => { Interlocked.Increment(ref Asked); return SyncFolder.ForBoxes(new SyncDisk(shared)); });
                Sync = Window.Ask(() => new CalendarSync(Store, means, (work, stop) => { stop.ThrowIfCancellationRequested(); return Window.Do(() => { work(); return Task.CompletedTask; }); }) { IsBeingEdited = Edited.Contains });
                // Twenty times faster than in the app.
                var clock = Stopwatch.StartNew();
                Sync.Host.Pause = (time, stop) => Task.Delay(TimeSpan.FromTicks(time.Ticks / 20), stop);
                Sync.Host.Opening = l => { l.Pause = Sync.Host.Pause; l.Clock = () => TimeSpan.FromTicks(clock.Elapsed.Ticks * 20); };
                Desk = Window.Ask(() => Sync.Desk(name)); Sync.Host.Changed += () => Window.Post(_ => Desk.Look(), null);
                Open(); if (before != null) Do(s => { before(s); return 0; });
                _tick.Elapsed += (_, _) => Window.Post(async _ => await Desk.Tick(), null); _tick.Start();
            }
            internal void Open() => Do(s => { s.Open(File, _password); return 0; });
            internal T Do<T>(Func<EventStore, T> what) => Window.Ask(() => what(Store));
            internal void With(Func<SyncDesk, Task> what) => Window.Do(() => what(Desk)).GetAwaiter().GetResult();
            internal string Titles => Do(s => string.Join(" ", s.Events.Select(e => e.Title).OrderBy(t => t, StringComparer.Ordinal)));
            internal Guid Write(string title, DateTime? start = null, int? reminder = null) => Do(s => { var e = New(title, start, reminder); s.Add(e); return e.Id; });
            internal string Says => Window.Ask(() => $"{Desk.Page}, {Desk.Message?.Key}, {string.Join(" ", new[] { Sync.Host.Say().Headline }.Concat(Sync.Host.Say().More).Select(l => l.Key.Substring(9)))}, {Sync.Host.Loop?.Broke}, {Sync.Host.Problem}, {Store.LoadError}, {Titles0}");
            private string Titles0 => string.Join(" ", Store.Events.Select(e => e.Title).OrderBy(t => t, StringComparer.Ordinal));
            /// <summary>And stays that way, because right after something was written it hasn't looked yet.</summary>
            internal bool IsFine { get { for (int i = 0; i < 6; i++) { if (Sync.Host.Say().Headline.Key != "Str_Sync_UpToDate") return false; Thread.Sleep(20); } return true; } }
            public void Dispose() { _tick.Dispose(); Window.Ask(() => { Desk.Dispose(); Sync.Dispose(); Store.Close(); return 0; }); Sync.Host.Ended.GetAwaiter().GetResult(); Window.Dispose(); }
        }

        private static CalendarEvent New(string title, DateTime? start = null, int? reminder = null)
        {
            var at = start ?? DateTime.Today.AddDays(1).AddHours(9);
            return new CalendarEvent { Title = title, Start = at, End = at.AddHours(1), ReminderMinutes = reminder };
        }
        private static void Until(Func<bool> so, Func<string> but)
        {
            var time = Stopwatch.StartNew(); bool yes; while (!(yes = so()) && time.Elapsed.TotalSeconds < 30) Thread.Sleep(30);
            Assert.True(yes, but());
        }

        /// <summary>The first one turns sync on, and the second one comes in with its code.</summary>
        private (Pc First, Pc Second) Two(string? password = null, Action<EventStore>? before = null)
        {
            Directory.CreateDirectory(Path.Combine(_root, "shared"));
            var first = Add("Steve-PC", password, before); first.With(d => d.TurnOn()); Assert.True(first.Desk.Page == SyncPage.Invite && first.Desk.Invitation != null, first.Says);
            var second = Add("Laptop"); Pair(first, second);
            first.With(d => d.Saved()); return (first, second);
        }
        private static void Pair(Pc first, Pc second)
        {
            string code = first.Window.Ask(() => first.Desk.LinkOf(first.Desk.Invitation!.Code)); second.With(d => { d.Open(SyncPage.Enter); return d.Enter(code); }); Assert.True(second.Desk.Page == SyncPage.Card, second.Says); second.With(d => d.Join());
            Until(() => first.Desk.Page == SyncPage.Guest, () => first.Says); first.With(d => d.LetIn()); Until(() => second.Desk.Page == SyncPage.Status && second.IsFine, () => second.Says); Until(() => first.Desk.Page is SyncPage.Code or SyncPage.Status, () => first.Says);
        }

        [Fact]
        public void Without_sync_nothing_connects_and_the_file_stays_as_it_is()
        {
            var pc = Add("Steve-PC", before: s => s.Add(New("one"))); Until(() => pc.Sync.Host.IsOff, () => pc.Says); pc.Do(s => { s.Close(); return 0; });
            byte[] was = File.ReadAllBytes(pc.File); pc.Open(); Until(() => pc.Sync.Host.IsOff, () => pc.Says); pc.Do(s => { s.Close(); return 0; }); Assert.Equal(was, File.ReadAllBytes(pc.File));
            pc.Open(); pc.Write("two"); Thread.Sleep(500); Assert.Equal(0, pc.Asked); Assert.Equal("Str_Sync_Off", pc.Sync.Host.Say().Headline.Key); Assert.False(pc.Do(s => s.TableExists("sync_items"))); Assert.False(Directory.Exists(Path.Combine(_root, "shared")));
        }

        [Fact]
        public void What_somebody_does_on_one_computer_is_on_the_other_a_moment_later()
        {
            var (pc, laptop) = Two(before: s => s.Add(New("one"))); Assert.Equal("one", laptop.Titles); Assert.Equal(("Work", 1L), (laptop.Desk.Card!.Name, laptop.Desk.Card.Items)); Assert.NotEmpty(pc.Do(s => s.ListBackups()));
            var soon = pc.Write("two", DateTime.Now.AddMinutes(5), 15); Until(() => laptop.Titles == "one two", () => laptop.Says);
            laptop.Do(s => { var e = s.Events.Single(x => x.Title == "one").Clone(); e.Location = "Room 5"; s.Update(e); return 0; }); Until(() => pc.Do(s => s.Events.Any(e => e.Location == "Room 5")), () => pc.Says);

            // Nothing in the calendar says that these have changed.
            Until(() => laptop.Do(s => s.DueReminders(DateTime.Now).Count) == 1, () => laptop.Says); laptop.Do(s => { s.DismissReminder(s.DueReminders(DateTime.Now).Single()); return 0; }); Until(() => pc.Do(s => s.DueReminders(DateTime.Now).Count) == 0, () => pc.Says);
            pc.Do(s => { Assert.Null(s.SaveTemplate(New("Standup"))); return 0; }); Until(() => laptop.Do(s => s.ListTemplates().Count) == 1, () => laptop.Says);

            pc.Do(s => { s.Delete(soon); return 0; }); Until(() => laptop.Titles == "one", () => laptop.Says); Until(() => pc.IsFine && laptop.IsFine, () => pc.Says + " | " + laptop.Says);
        }

        [Fact]
        public void A_locked_calendar_counts_what_arrives_and_shows_it_after_the_password()
        {
            var (pc, laptop) = Two("secret", s => s.Add(New("one"))); Until(() => pc.IsFine, () => pc.Says); pc.Do(s => { s.Close(); return 0; }); Assert.Null(pc.Sync.Host.Loop); Until(() => pc.Sync.Host.Arrived == 0, () => pc.Says);
            laptop.Write("two"); laptop.Write("three"); Until(() => pc.Sync.Host.Arrived == 2, () => pc.Sync.Host.Arrived + ", " + laptop.Says); Assert.Equal("", pc.Titles);
            pc.Open(); Until(() => pc.Titles == "one three two" && pc.IsFine, () => pc.Says); Assert.Null(pc.Sync.Host.Arrived);
            // One without a password has nobody who would read a number.
            Until(() => laptop.IsFine, () => laptop.Says); laptop.Do(s => { s.Close(); return 0; }); Until(() => laptop.Sync.Host.Ended.IsCompleted, () => laptop.Says); Assert.Null(laptop.Sync.Host.Arrived);
        }

        [Fact]
        public void An_appointment_that_somebody_types_in_waits_and_both_texts_are_kept()
        {
            var (pc, laptop) = Two(before: s => s.Add(New("one"))); var id = pc.Do(s => s.Events.Single().Id); pc.Window.Ask(() => pc.Edited.Add(id)); int arrived = 0; pc.Store.Changed += () => { if (pc.Sync.IsArriving) arrived++; };
            laptop.Do(s => { var e = s.Events.Single().Clone(); e.Title = "from the laptop"; s.Update(e); s.Add(New("other")); return 0; }); Until(() => pc.Titles == "one other" && pc.Says.Contains("ToShow"), () => pc.Says); Assert.True(arrived > 0);
            pc.Do(s => { int seen = arrived; var e = s.Events.Single(x => x.Id == id).Clone(); e.Title = "from the PC"; pc.Edited.Clear(); s.Update(e); Assert.Equal(seen, arrived); return 0; });
            Until(() => pc.Titles.Contains("from the PC") && pc.Titles.Contains("from the laptop") && laptop.Titles == pc.Titles && pc.IsFine && laptop.IsFine, () => pc.Says + " | " + laptop.Says);
        }

        [Fact]
        public void An_editor_that_is_closed_without_saving_lets_the_other_text_in()
        {
            var (pc, laptop) = Two(before: s => s.Add(New("one"))); pc.Window.Ask(() => pc.Edited.Add(pc.Store.Events.Single().Id));
            laptop.Do(s => { var e = s.Events.Single().Clone(); e.Title = "from the laptop"; s.Update(e); return 0; }); Until(() => pc.Says.Contains("ToShow"), () => pc.Says); Assert.Equal("one", pc.Titles);
            pc.Window.Ask(() => { pc.Edited.Clear(); pc.Sync.EditEnded(); return 0; }); Until(() => pc.Titles == "from the laptop" && pc.IsFine, () => pc.Says);
        }

        [Fact]
        public void Another_calendar_and_another_password_in_the_middle_of_it()
        {
            var (pc, laptop) = Two(before: s => s.Add(New("one"))); string other = Path.Combine(_root, "Steve-PC", "Other.kcal");
            pc.Do(s => { s.Open(other); s.Add(New("private")); return 0; }); Until(() => pc.Sync.Host.IsOff, () => pc.Says); laptop.Write("two"); Until(() => laptop.IsFine, () => laptop.Says); Assert.Equal("private", pc.Titles); Assert.DoesNotContain("private", laptop.Titles);
            pc.Open(); Until(() => pc.Titles == "one two", () => pc.Says); pc.Do(s => { s.SetPassword("new"); return 0; }); laptop.Write("three"); Until(() => pc.Titles == "one three two" && pc.IsFine, () => pc.Says);
            for (int i = 0; i < 8; i++) pc.Do(s => { s.Close(); if (i % 3 == 0) Thread.Sleep(i * 12); s.Open(pc.File, "new"); return 0; }); pc.Write("four"); Until(() => laptop.Titles == "four one three two", () => laptop.Says + " | " + pc.Says);
        }

        [Fact]
        public void A_backup_beside_the_calendar_is_a_copy_and_takes_nothing()
        {
            var (pc, laptop) = Two(before: s => s.Add(New("one"))); Until(() => pc.IsFine, () => pc.Says); string backup = pc.Do(s => s.BackupNow(DateTime.Now)!), copy = Path.Combine(_root, "Steve-PC", "Work 2.kcal"); File.Copy(backup, copy);
            pc.Do(s => { s.Open(copy); return 0; }); Until(() => pc.Sync.Host.IsOff, () => pc.Says); Assert.Equal("Str_Sync_Copy", pc.Sync.Host.Say().Headline.Key); laptop.Write("two"); Until(() => laptop.IsFine, () => laptop.Says); Assert.Equal("one", pc.Titles);
        }

        [Fact]
        public void Sync_does_not_start_without_a_backup()
        {
            var pc = Add("Steve-PC", before: s => s.Add(New("one"))); Until(() => pc.Sync.Host.IsOff, () => pc.Says); File.WriteAllText(pc.Do(s => EventStore.BackupDirFor(s.FilePath)), "a file where the folder should be");
            pc.With(d => d.TurnOn()); Assert.Equal("Str_Sync_NoBackup", pc.Desk.Message?.Key); Assert.Equal(SyncPage.Off, pc.Desk.Page); Assert.False(pc.Do(s => s.TableExists("sync_items")));
        }

        [Fact]
        public void The_app_keeps_a_calendar_to_50_MB()
        {
            Assert.Equal("50 MB", SyncWriter.InBytes(Add("Steve-PC").Sync.Host.Allowed));
        }
    }
}

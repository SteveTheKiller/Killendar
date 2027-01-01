using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KillerFamily.Sync;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>
    /// Three computers where people do anything at any time: new appointments, series, moved and
    /// deleted dates, cut series, categories, templates, undo, imports, an older version that writes
    /// into the file, restarts, and saves that fail. In the end all three have to show the same, and
    /// whatever somebody typed is there unless somebody who saw it has replaced it.
    /// KILLENDAR_SYNC_RUNS sets how many more to run than the usual few, and KILLENDAR_SYNC_FROM where they begin.
    /// </summary>
    [Collection("Calendar settings")]
    public sealed class SyncedCalendarRandomTests
    {
        public static IEnumerable<object[]> Seeds()
        {
            int from = Number("KILLENDAR_SYNC_FROM", 1), runs = Number("KILLENDAR_SYNC_RUNS", 6);
            return Enumerable.Range(from, runs).Select(s => new object[] { s });
        }
        private static int Number(string name, int usual) => int.TryParse(Environment.GetEnvironmentVariable(name), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : usual;

        private sealed class Failed : Exception { }

        private readonly HashSet<string> _typed = [], _replaced = [];
        private readonly List<string> _done = [];
        private Random _dice = new(0);
        private int _named;

        [Theory]
        [MemberData(nameof(Seeds))]
        public void EverybodyEndsUpWithTheSame(int seed)
        {
            _dice = new Random(seed);
            using var them = new SyncedCalendars();
            var pcs = new List<SyncedCalendars.Pc> { them.Add(s => { for (int i = _dice.Next(4); i > 0; i--) New(s); }, SomeZone()), them.Add(s => { for (int i = _dice.Next(3); i > 0; i--) New(s); }, SomeZone()) };
            int late = _dice.Next(20, 60);
            pcs[1].Slow = seed % 2 == 0;
            try
            {
                for (int i = 0; i < 90; i++)
                {
                    var there = new HashSet<string>(pcs.SelectMany(p => Titles(p.Store).Keys));
                    if (_typed.FirstOrDefault(t => !_replaced.Contains(t) && !there.Contains(t)) is { } lost) Assert.Fail(lost + " is lost");
                    if (i == late) pcs.Add(them.Add(s => { for (int n = _dice.Next(4); n > 0; n--) New(s); if (_dice.Next(2) == 0) s.AddCategory("Band", "#FF010203"); }, SomeZone()));
                    var pc = pcs[_dice.Next(pcs.Count)];
                    pc.Enter();
                    if (pc.Zone != null && _dice.Next(30) == 0)
                    {
                        pc.Zone = SomeZone(); _done.Add(pc.Name + " travels to " + pc.Zone);
                        // Either the app looks at the clock first, or sync does.
                        if (_dice.Next(2) == 0) { pc.Enter().FollowClock(); Assert.Null(pc.Store.LoadError); } else pc.Sync();
                    }
                    if (_dice.Next(4) == 0) { _done.Add(pc.Name + " syncs"); pc.Sync(); pc.IsQuiet(); continue; }
                    if (_dice.Next(25) == 0) { _done.Add("all sync"); them.Sync(); continue; }
                    var before = Titles(pc.Store);
                    Do(pc);
                    // A series and its changed dates often have one title, and each can lose it on another computer.
                    var after = Titles(pc.Store); _replaced.UnionWith(before.Where(t => !after.TryGetValue(t.Key, out int n) || n < t.Value).Select(t => t.Key));
                }
                _done.Add("all sync"); them.Sync();
                foreach (var pc in pcs) pc.Restart();
                _done.Add("all sync after a restart"); them.Sync();

                var all = Titles(pcs[0].Store);
                foreach (string t in _typed) Assert.True(_replaced.Contains(t) || all.ContainsKey(t), t + " is lost");
            }
            catch (Exception ex) { throw new InvalidOperationException("seed " + seed + " after\n" + string.Join("\n", _done.Skip(Math.Max(0, _done.Count - 40))) + "\n" + ex, ex); }
        }

        /// <summary>
        /// The second one is a phone with a password. While it's locked it only hears when something is, and what it wants to remind
        /// of then has to be what the calendar wants to remind of as soon as somebody unlocks it.
        /// </summary>
        [Theory]
        [MemberData(nameof(Seeds))]
        public void ALockedPhoneRemindsOfTheSame(int seed)
        {
            _dice = new Random(seed);
            using var them = new SyncedCalendars(server: true);
            void Some(EventStore s) { for (int i = 2 + _dice.Next(4); i > 0; i--) New(s); }
            var pcs = new List<SyncedCalendars.Pc> { them.Add(Some, SomeZone()), them.Add(Some, SomeZone()), them.Add(Some, SomeZone()) };
            var phone = pcs[1]; var others = new[] { pcs[0], pcs[2] }; var now = new DateTime(2026, 1, 12, 8, 0, 0, DateTimeKind.Utc);
            try
            {
                for (int round = 0; round < 4; round++)
                {
                    for (int i = _dice.Next(14); i > 0; i--) { var pc = pcs[_dice.Next(3)]; pc.Enter(); if (_dice.Next(5) == 0) Answer(pc, now); else Do(pc); if (_dice.Next(3) == 0) { pc.Sync(); _done.Add(pc.Name + " syncs"); } }
                    phone.Sync();
                    if (_dice.Next(2) == 0) { them.Unreachable = true; for (int i = _dice.Next(4); i > 0; i--) { Do(phone); phone.Sync(); } them.Unreachable = false; _done.Add("that was without a connection"); }
                    for (int i = _dice.Next(4); i > 0; i--) { phone.Enter(); if (_dice.Next(3) == 0) Answer(phone, now); else Do(phone); }   // sync hasn't seen those
                    phone.Enter(); phone.Lock(now.ToLocalTime()); _done.Add("the phone locks");

                    for (int i = _dice.Next(12); i > 0; i--)
                    {
                        var pc = others[_dice.Next(2)]; pc.Enter(); if (_dice.Next(4) == 0) Answer(pc, now); else Do(pc);
                        if (_dice.Next(3) > 0) { pc.Sync(); _done.Add(pc.Name + " syncs"); }
                        if (_dice.Next(4) == 0) { var some = phone.Look(); if (_dice.Next(3) > 0) phone.Planned(some, now.ToLocalTime()); _done.Add("the phone looks"); }
                    }
                    if (_dice.Next(2) == 0)
                    {
                        // Somebody unlocks it in between, without a connection, and adds to what sync hasn't seen.
                        var some = phone.Look(); phone.Planned(some, now.ToLocalTime()); them.Unreachable = true; phone.Restart(); if (_dice.Next(2) == 0) phone.Sync(); if (_dice.Next(2) == 0) phone.Plan(now.ToLocalTime());
                        now = now.AddMinutes(_dice.Next(2000)); if (_dice.Next(3) > 0) { if (_dice.Next(3) == 0) Answer(phone, now); else Do(phone); }
                        phone.Enter(); phone.Lock(now.ToLocalTime()); them.Unreachable = false; _done.Add("the phone was unlocked without a connection");
                        for (int i = _dice.Next(3); i > 0; i--) { var pc = others[_dice.Next(2)]; pc.Enter(); Do(pc); pc.Sync(); _done.Add(pc.Name + " syncs"); }
                    }
                    foreach (var pc in others.Concat(others)) pc.Sync();
                    now = now.AddDays(_dice.Next(1, 8)).AddMinutes(_dice.Next(1000));
                    var page = phone.Look(); phone.Planned(page, now.ToLocalTime()); var all = EventStore.PlannedWhileLocked(page, [], now.ToLocalTime(), TimeSpan.FromDays(400)); var kept = Left(phone.Reminders, now);
                    phone.Restart(); phone.Sync(); phone.IsQuiet(); _done.Add("the phone is unlocked");

                    var arrived = new HashSet<ItemName>(page.All.Select(o => o.Times.Name)); var later = Later(phone, arrived);
                    // One that came while it was locked can have another row in the calendar. An answer about it finds that the same way.
                    IEnumerable<(DueReminder Reminder, bool Snoozed)> Rows(IEnumerable<(DueReminder Reminder, bool Snoozed)> plan) => plan.Select(p => (phone.Store.GetById(p.Reminder.Id) != null ? p.Reminder : p.Reminder with { Id = phone.Store.RowOfItem(p.Reminder.Id) }, p.Snoozed));
                    // An older plan doesn't reach as far as a new one.
                    var open = Said(phone.Store.PlannedReminders(now.ToLocalTime(), TimeSpan.FromDays(400)), later, now.AddDays(300));
                    foreach (var (what, closed) in new[] { ("everything it knows", Said(Rows(all), later, now.AddDays(300))), ("what it has planned", Said(Rows(kept), later, now.AddDays(300))) })
                        Assert.True(open.SequenceEqual(closed), "locked, by " + what + ", it says\n" + string.Join("\n", closed.Except(open)) + "\nand then the calendar says\n" + string.Join("\n", open.Except(closed)));
                    Assert.All(all, p => Assert.Equal("", p.Reminder.Title + p.Reminder.Location));
                }
            }
            catch (Exception ex) { throw new InvalidOperationException("seed " + seed + " after\n" + string.Join("\n", _done.Skip(Math.Max(0, _done.Count - 40))) + "\n" + ex, ex); }
        }

        /// <summary>What an older plan comes to by now. Of what's due, only the latest date of a series counts, and only for a day.</summary>
        private static IEnumerable<(DueReminder Reminder, bool Snoozed)> Left(List<(DueReminder Reminder, bool Snoozed)> plan, DateTime nowUtc) => plan.Where(p => p.Reminder.Fire.ToUniversalTime() > nowUtc)
            .Concat(plan.Where(p => p.Reminder.Fire.ToUniversalTime() <= nowUtc && p.Reminder.End.ToUniversalTime() + Reminders.MissedGrace > nowUtc).GroupBy(p => p.Reminder.Id).Select(g => g.OrderBy(p => p.Reminder.Start.ToUniversalTime()).Last())).ToList();

        /// <summary>One that was snoozed until long after its appointment never rings, whoever plans it.</summary>
        private static List<string> Said(IEnumerable<(DueReminder Reminder, bool Snoozed)> all, HashSet<Guid> later, DateTime upto) => [.. all.Where(p => !later.Contains(p.Reminder.Id) &&
                p.Reminder.Fire.ToUniversalTime() < upto && p.Reminder.Fire.ToUniversalTime() < p.Reminder.End.ToUniversalTime() + Reminders.MissedGrace)
            .Select(p => p.Reminder.Id + " " + p.Reminder.Occurrence.ToString("s") + " " + p.Reminder.Start.ToString("s") + " to " + p.Reminder.End.ToString("s") + (p.Reminder.AllDay ? " all day" : "") + " at " + p.Reminder.Fire.ToString("s") + (p.Snoozed ? " again" : "")).OrderBy(s => s, StringComparer.Ordinal)];

        /// <summary>Two things only come out after unlocking. The phone itself makes the copy of a text that was changed twice. And what one has
        /// that somebody deleted while somebody else changed it depends on what each has heard of, until all have told each other.</summary>
        private static HashSet<Guid> Later(SyncedCalendars.Pc phone, HashSet<ItemName> arrived) => phone.In(() =>
        {
            var states = ((ISyncStore)phone.App).All().Where(e => e.Name.Kind == EventStore.Syncing.Event && e.State is { Deleted: false }).Select(e => e.State!).ToList();
            string? Of(SyncItem s) => s.Shown("of")?.Here is { } of ? System.Text.Encoding.UTF8.GetString(of).Substring(0, 32) : null;
            var items = new HashSet<string>(states.Where(s => s.Shown(SyncItem.CopyPart) != null && !arrived.Contains(s.Name) || s.Gone.Count > 0).Select(s => s.Id.ToString()));
            // What happens to a series happens to its changed dates.
            return new HashSet<Guid>(states.Where(s => items.Contains(s.Id.ToString()) || Of(s) is { } of && items.Contains(of)).Select(s => phone.App.RowOf(s.Id)));
        });

        /// <summary>Somebody reads a reminder.</summary>
        private void Answer(SyncedCalendars.Pc pc, DateTime nowUtc)
        {
            var now = nowUtc.ToLocalTime();
            if (Any(pc.Store.DueReminders(now)) is not { } due) return;
            _done.Add(pc.Name + " has read the reminder of " + due.Title);
            if (_dice.Next(3) == 0) pc.Store.SnoozeReminder(due, now.AddDays(_dice.Next(5)).AddMinutes(10)); else pc.Store.DismissReminder(due);
        }

        private static readonly string[] Zones = ["America/Los_Angeles", "Europe/Berlin", "Asia/Tokyo", "Asia/Kolkata", "Australia/Sydney"];
        private string? SomeZone() => TestPlatform.Windows ? null : Zones[_dice.Next(Zones.Length)];

        /// <summary>Every title, and how many rows have it.</summary>
        private static Dictionary<string, int> Titles(EventStore store) => store.Events.Select(e => Bare(e.Title)).Concat(store.ListTemplates().Select(t => Bare(t.Title + "/" + t.Location))).GroupBy(t => t).ToDictionary(t => t.Key, t => t.Count());
        /// <summary>Without the device's name that a copy gets.</summary>
        private static string Bare(string title) => System.Text.RegularExpressions.Regex.Replace(title, @" \([^)]*\)( \d+)?", "");
        private string Name(string what) { string name = what + ++_named + "."; _typed.Add(name); return name; }

        private static readonly string[] Categories = ["Red", "Blue", "Work", "Band", "work", "Übung"];
        private string SomeCategories() => string.Join(", ", Enumerable.Range(0, _dice.Next(3)).Select(_ => Categories[_dice.Next(Categories.Length)]));

        private CalendarEvent New(EventStore store)
        {
            var start = new DateTime(2026, 1, 5).AddDays(_dice.Next(40)); bool day = _dice.Next(4) == 0;
            if (!day) start = start.AddHours(_dice.Next(6, 21)).AddMinutes(15 * _dice.Next(4));
            var e = new CalendarEvent
            {
                Title = Name("a"), Start = start, End = day ? start.AddDays(1 + _dice.Next(3)) : start.AddMinutes(30 * (1 + _dice.Next(5))), AllDay = day,
                Categories = SomeCategories(), ReminderMinutes = _dice.Next(3) == 0 ? 5 * _dice.Next(5) : null, Location = _dice.Next(2) == 0 ? "place " + _dice.Next(9) : "",
            };
            if (_dice.Next(2) == 0) Repeat(e);
            store.Add(e);
            Assert.Null(store.LoadError);
            return e;
        }
        private void Repeat(CalendarEvent e)
        {
            e.Repeat = (RepeatFreq)_dice.Next(1, 4); e.RepeatInterval = _dice.Next(1, 3); e.RepeatWeekStart = (DayOfWeek)_dice.Next(2);
            e.RepeatDays = e.Repeat == RepeatFreq.Weekly && _dice.Next(2) == 0 ? [e.Start.DayOfWeek, (DayOfWeek)(((int)e.Start.DayOfWeek + 2) % 7)] : [];
            if (e.Repeat == RepeatFreq.Monthly && _dice.Next(2) == 0) e.RepeatMonthWeek = 1;
            if (_dice.Next(2) == 0) e.RepeatCount = _dice.Next(3, 12); else e.RepeatUntil = e.Start.Date.AddDays(_dice.Next(10, 90));
            if (_dice.Next(4) == 0) e.ExtraDates = [e.Start.Date.AddDays(3)];
            if (_dice.Next(6) == 0) e.RepeatShift = 1;
        }

        private T? Any<T>(IReadOnlyList<T> of) where T : class => of.Count == 0 ? null : of[_dice.Next(of.Count)];

        private void Edit(CalendarEvent e)
        {
            switch (_dice.Next(6))
            {
                case 0: e.Title = Name("t"); break;
                case 1: e.Start = e.Start.AddDays(_dice.Next(-3, 4)); e.End = e.End > e.Start ? e.End : e.Start.AddHours(1); break;
                case 2: e.Categories = SomeCategories(); break;
                case 3: e.ReminderMinutes = _dice.Next(2) == 0 ? _dice.Next(60) : null; break;
                case 4: e.Location = "place " + _dice.Next(9); break;
                default: e.Title = Name("t"); if (!e.AllDay) { e.Start = e.Start.AddHours(1); e.End = e.End.AddHours(1); } break;
            }
        }

        private void Do(SyncedCalendars.Pc pc)
        {
            var store = pc.Store; string what;
            var dates = store.GetInRange(new DateTime(2026, 1, 1), new DateTime(2026, 5, 1)).Where(e => e.IsOccurrence || e.IsSeries || e.IsOverride).OrderBy(e => e.Start).ThenBy(e => e.Title, StringComparer.Ordinal).ToList();
            var singles = store.Events.Where(e => !e.IsSeries && !e.IsOverride).OrderBy(e => e.Title, StringComparer.Ordinal).ToList();
            var masters = store.Events.Where(e => e.IsSeries).OrderBy(e => e.Title, StringComparer.Ordinal).ToList();
            switch (_dice.Next(24))
            {
                case 0: case 1: what = "adds " + New(store).Title; break;
                case 2: case 3: case 4:
                    if (Any(singles) is { } single) { what = "edits " + single.Title; var e = single.Clone(); Edit(e); store.Update(e); } else what = "has nothing to edit";
                    break;
                case 5:
                    if (Any(singles) is { } gone) { what = "deletes " + gone.Title; store.Delete(gone.Id); } else what = "has nothing to delete";
                    break;
                case 6: case 7: case 8:
                    if (Any(dates) is { } date) { what = "changes one date " + On(date); var e = date.Clone(); Edit(e); store.SaveOccurrence(e); } else what = "has no series";
                    break;
                case 9: case 10:
                    if (Any(dates) is { } skip) { what = "deletes one date " + On(skip); store.DeleteOccurrence(skip); } else what = "has no series";
                    break;
                case 11: case 12:
                    if (Any(dates) is { } all) { what = "edits all of " + On(all); var e = all.Clone(); Edit(e); if (_dice.Next(3) == 0) Repeat(e); store.UpdateSeries(e); } else what = "has no series";
                    break;
                case 13: case 14:
                    if (Any(dates) is { } following && store.CanSplit(following)) { what = "edits " + On(following) + " and following"; var e = following.Clone(); Edit(e); store.UpdateFollowing(e); } else what = "can't cut";
                    break;
                case 15:
                    if (Any(dates) is { } last && store.CanSplit(last)) { what = "deletes " + On(last) + " and following"; store.DeleteFollowing(last); } else what = "can't cut";
                    break;
                case 16:
                    if (Any(masters) is { } series && _dice.Next(2) == 0) { what = "deletes the series " + series.Title; store.DeleteSeries(series.Id); } else what = "leaves the series";
                    break;
                case 17: what = "undo " + store.Undo(); break;
                case 18: what = _dice.Next(2) == 0 ? "redo " + store.Redo() : "restores " + (Any(store.ListDeleted()) is { } trash && store.RestoreDeleted(trash.Id)); break;
                case 19:
                    var categories = store.ListCategories(); string c = categories.Count > 0 ? categories[_dice.Next(categories.Count)].Name : "", other = Categories[_dice.Next(Categories.Length)] + (_dice.Next(2) == 0 ? "" : "2");
                    switch (_dice.Next(4))
                    {
                        case 0: what = "adds category " + other + " " + store.AddCategory(other, "#FF00000" + _dice.Next(9)); break;
                        case 1: what = "deletes category " + c; if (c.Length > 0) store.DeleteCategory(c); break;
                        case 2: what = "colors category " + c; if (c.Length > 0) store.SetCategoryColor(c, "#FF00000" + _dice.Next(9)); break;
                        // The app asks for another name if there's one with this one.
                        default: what = "calls category " + c + " " + other; if (c.Length > 0 && !categories.Any(o => o.Name != c && string.Equals(o.Name, other, StringComparison.OrdinalIgnoreCase))) store.RenameCategory(c, other); break;
                    }
                    break;
                case 20:
                    if (_dice.Next(3) == 0 && Any(store.ListTemplates()) is { } old) { what = "deletes template " + old.Title; Assert.Null(store.DeleteTemplate(old.Title)); break; }
                    string title = "template " + _dice.Next(3), place = "/r" + ++_named + ".";
                    what = "saves " + title + place; _typed.Add(title + place);
                    Assert.Null(store.SaveTemplate(new CalendarEvent { Title = title, Location = place.Substring(1), Start = new DateTime(2026, 1, 5, 9, 0, 0), End = new DateTime(2026, 1, 5, 10, 0, 0), Categories = SomeCategories() }));
                    break;
                case 21:
                    what = "imports";
                    store.ImportEvents(Enumerable.Range(0, _dice.Next(1, 4)).Select(_ => new CalendarEvent { Title = Name("i"), Start = new DateTime(2026, 2, 1).AddHours(_dice.Next(500)), End = new DateTime(2026, 3, 1), Categories = SomeCategories(), ExternalUid = "uid" + _named }).ToList());
                    break;
                case 22:
                    if (_dice.Next(2) == 0) { what = "restarts"; pc.Restart(); break; }
                    what = "has an older version that writes " + Name("o");
                    if (Any(singles) is { } theirs) pc.Sql("UPDATE events SET title = $p0 WHERE id = $p1", _typed.Last(), theirs.Id.ToString()); else _typed.Remove(_typed.Last());
                    pc.In(() => true);   // it reads the file again
                    break;
                default:
                    what = "can't save";
                    Assert.Throws<Failed>(() => pc.In<bool>(() =>
                    {
                        var kept = (ISyncStore)pc.App; var book = new SyncBook(kept, pc.Me.Keys, SyncLoop.ListOf(kept)!, SyncLoop.KeysOf(kept)!);
                        foreach (var step in pc.App.Changes()) pc.App.Write(book.Change(step));
                        pc.App.Write(book.Show(pc.App.Ready));
                        throw new Failed();
                    }));
                    break;
            }
            _done.Add(pc.Name + " " + what);
            Assert.Null(store.LoadError);
        }
        private static string On(CalendarEvent e) => e.Title + " on " + e.Start.ToString("MM-dd", CultureInfo.InvariantCulture);
    }
}

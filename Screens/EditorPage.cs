using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Layout;
using Avalonia.Media;
using Killendar.Models;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>One appointment, new or not, with everything that can be changed about it. What it becomes in
    /// the file is up to <see cref="Draft"/>.</summary>
    internal sealed class EditorPage : Page
    {
        private readonly StackPanel _when = new() { Spacing = 6 }, _repeat = new() { Spacing = 6 }, _scope = new() { Spacing = 6 };
        private readonly WrapPanel _categories = Chips();
        private readonly Border _reminder = new();
        private readonly TextBlock _wrong;

        internal EditorPage(AppView app, Draft draft) : base(app)
        {
            Draft = draft;
            _wrong = Wrong();
            _wrong.Margin = new(18, 0, 18, 8);
            var all = new StackPanel { Spacing = 6 };
            if (draft.IsOneOfMany) { all.Children.Add(_scope); FillScope(); }
            var title = Entry("Fld_Title", draft.Title, text => draft.Title = text);
            all.Children.AddRange([Label("Fld_Title"), K.Field(title)]);
            all.Children.Add(_when);
            all.Children.AddRange([Label("Fld_Location"), K.Field(Entry("Fld_Location", draft.Location, text => draft.Location = text))]);
            all.Children.AddRange([Label("Fld_Categories"), _categories]);
            all.Children.Add(_repeat);
            all.Children.AddRange([Label("Fld_Reminder"), _reminder]);
            all.Children.Add(Line(W["Chk_ShowAsFree"], null, K.Switch(draft.IsFree, W["Chk_ShowAsFree"], on => draft.IsFree = on)));
            var notes = Entry("Fld_Description", draft.Description, text => draft.Description = text);
            (notes.AcceptsReturn, notes.TextWrapping, notes.MinHeight, notes.VerticalContentAlignment) = (true, TextWrapping.Wrap, 92, VerticalAlignment.Top);
            notes.Margin = new(0, 12);
            all.Children.AddRange([Label("Fld_Description"), K.Field(notes)]);
            var people = Entry("Fld_Attendees", draft.Attendees, text => draft.Attendees = text);
            people.PlaceholderText = W["Hint_Attendees"];
            TextInputOptions.SetContentType(people, TextInputContentType.Email);
            all.Children.AddRange([Label("Fld_Attendees"), K.Field(people)]);
            if (draft.Meeting is { } meeting) ShowMeeting(all, meeting);
            if (!draft.IsNew)
            {
                var delete = K.TextButton(W["Btn_Delete"], () => _ = Delete(), "WarnBrush");
                (delete.HorizontalAlignment, delete.Margin) = (HorizontalAlignment.Center, new(0, 14, 0, 0));
                all.Children.Add(delete);
            }
            FillWhen();
            FillCategories();
            FillRepeat();
            FillReminder();
            Child = Titled(W[draft.IsNew ? "Side_New" : "Side_Edit"], all, K.TextButton(W["Btn_Save"], Save), _wrong);
            if (draft.IsNew && draft.Title.Length == 0) AttachedToVisualTree += (_, _) => Kit.Focus(title);
        }

        internal Draft Draft { get; }

        // ---- The parts it is made of ----

        private static WrapPanel Chips() => new() { ItemSpacing = 6, LineSpacing = 6 };

        private TextBlock Label(string key)
        {
            var label = K.Text(W[key], 12.5, "MutedTextBrush");
            label.Margin = new(0, 12, 0, 0);
            return label;
        }

        private TextBox Entry(string key, string text, Action<string> changed)
        {
            var box = K.Box("");
            AutomationProperties.SetName(box, W[key]);
            box.Text = text;
            box.TextChanged += (_, _) => { changed(box.Text ?? ""); _wrong.IsVisible = false; };
            return box;
        }

        private static string Digits(string? text) =>
            string.Concat((text ?? "").Where(char.IsDigit).Select(c => CharUnicodeInfo.GetDecimalDigitValue(c).ToString(CultureInfo.InvariantCulture)));

        private Border Count(string name, int value, Action<int> changed)
        {
            var box = K.Box("");
            AutomationProperties.SetName(box, name);
            TextInputOptions.SetContentType(box, TextInputContentType.Digits);
            (box.MaxLength, box.MinWidth) = (4, 44);
            box.Text = value > 0 ? value.ToString(CultureInfo.CurrentCulture) : "";
            box.TextChanged += (_, _) => changed(int.TryParse(Digits(box.Text), NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0);
            return K.Field(box);
        }

        // A field that is tapped instead of typed in.
        private Tap Choose(string label, string shown, Action action, string? heard = null)
        {
            var row = new DockPanel();
            var arrow = K.Icon("down", 11, "MutedTextBrush");
            DockPanel.SetDock(arrow, Dock.Right);
            row.Children.AddRange([arrow, K.Text(shown, 16, wrap: TextWrapping.NoWrap)]);
            var tap = K.Button(row, label + ", " + (heard ?? shown), action, 50);
            (tap.HorizontalAlignment, tap.HorizontalContentAlignment, tap.Padding) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch, new(12, 0));
            (tap.BorderBrush, tap.BorderThickness) = (K.P["InputBorderBrush"], new(1));
            tap.Colors(K.P["InputFieldBrush"], K.P["RowHoverBrush"]);
            return tap;
        }

        // ---- When ----

        private void FillWhen()
        {
            _when.Children.Clear();
            string allDay = W["Phone_AllDay"];
            _when.Children.Add(Line(allDay, null, K.Switch(Draft.AllDay, allDay, on => { Draft.AllDay = on; FillWhen(); FillReminder(); })));
            Moment("Fld_Starts", Draft.Start, value => Draft.Start = value);
            Moment("Fld_Ends", Draft.End, value => Draft.End = value);
        }

        private void Moment(string key, DateTime value, Action<DateTime> changed)
        {
            string name = W[key], date = DateFormatManager.Format(value);
            void Change(DateTime to)
            {
                changed(to);
                FillWhen();
                FillRepeat();   // the weekday it repeats on may be another one now
            }
            var row = new Grid { ColumnDefinitions = new(Draft.AllDay ? "*" : "*,Auto"), ColumnSpacing = 8 };
            // Beside a weekday in Arabic letters, the parts of 2026-12-13 would change places. The two signs
            // around it keep it in one piece.
            string shown = W.IsRightToLeft ? "⁦" + date + "⁩" : date;
            row.Children.Add(Choose(name, CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(value.DayOfWeek) + ", " + shown,
                () => Pickers.Date(App, name, value.Date, day => Change(day + value.TimeOfDay)), date));
            if (!Draft.AllDay)
            {
                var clock = Choose(name, DateFormatManager.Time(value), () => Pickers.Time(App, name, value.TimeOfDay, time => Change(value.Date + time)));
                clock.MinWidth = 122;
                Grid.SetColumn(clock, 1);
                row.Children.Add(clock);
            }
            _when.Children.AddRange([Label(key), row]);
        }

        // ---- Categories ----

        private void FillCategories()
        {
            _categories.Children.Clear();
            var assigned = EventStore.SplitCategories(Draft.Categories);
            // One that is not defined here, as from another app, stays until it is taken off.
            var names = CategoryDefinitions.Order.Select(c => c.Name).ToList();
            names.AddRange(assigned.Where(a => !names.Contains(a, StringComparer.OrdinalIgnoreCase)));
            foreach (string name in names)
            {
                var color = Color.Parse(CategoryDefinitions.HexOf(name));
                bool isFirst = assigned.Count > 0 && string.Equals(assigned[0], name, StringComparison.OrdinalIgnoreCase);
                var chip = K.Chip(name, Draft.Has(name), () => { Draft.Toggle(name); FillCategories(); }, color: color);
                if (isFirst && chip.Content is TextBlock text) text.FontWeight = FontWeight.Bold;
                _categories.Children.Add(chip);
            }
            _categories.Children.Add(K.Chip(W["Phone_NewCategory"], false, NewCategory, icon: "plus"));
        }

        private void NewCategory()
        {
            FillCategories();
            var name = K.Box(W["Phone_Name"]);
            var wrong = Wrong();
            var colors = new WrapPanel();
            string picked = Palette.Accents[0];
            Dialog dialog = null!;
            static Color Of(string accent) => new Palette("Dark", accent).Color("PrimaryBrush");
            void Paint()
            {
                colors.Children.Clear();
                foreach (string accent in Palette.Accents)
                {
                    var dot = new Border
                    {
                        Width = 34, Height = 34, CornerRadius = new(17), BorderThickness = new(accent == picked ? 2 : 0), BorderBrush = K.P.Flat("TextBrush"),
                        Child = new Ellipse { Fill = new SolidColorBrush(Of(accent)), Width = 25, Height = 25 },
                    };
                    var tap = K.Button(dot, W["Color_" + accent], () => { picked = accent; Paint(); });
                    if (accent == picked) AutomationProperties.SetItemStatus(tap, W["Kc_FlagActive"]);
                    colors.Children.Add(tap);
                }
            }
            void Add()
            {
                // A comma separates the names in an appointment, so none can have one.
                string text = (name.Text ?? "").Replace(",", "", StringComparison.Ordinal).Trim();
                if (text.Length == 0) { wrong.Say(W["Cat_NeedName"]); return; }
                if (App.Store.ListCategories().Any(c => string.Equals(c.Name, text, StringComparison.OrdinalIgnoreCase))) { wrong.Say(W["Cat_Exists"]); return; }
                var color = Of(picked);
                if (!App.Store.AddCategory(text, $"#{color.R:X2}{color.G:X2}{color.B:X2}")) { wrong.Say(App.Store.LoadError ?? ""); return; }
                if (!Draft.Has(text)) Draft.Toggle(text);
                App.Close(dialog);
                FillCategories();
            }
            name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Add(); } };
            name.TextChanged += (_, _) => wrong.IsVisible = false;
            Paint();
            dialog = Dialogs.Custom(App, W["Phone_NewCategory"], new StackPanel { Spacing = 10, Children = { K.Field(name), colors, wrong, K.Primary(W["Btn_CatAdd"], Add) } });
            Kit.Focus(name);
        }

        // ---- Repeats ----

        private void FillScope()
        {
            _scope.Children.Clear();
            var chips = Chips();
            void Add(string key, Reach reach)
            {
                chips.Children.Add(K.Chip(W[key], Draft.Reach == reach, () => { Draft.Reach = reach; FillScope(); FillRepeat(); }));
            }
            Add("Btn_ThisDate", Reach.ThisDate);
            if (Draft.CanFollow) Add("Btn_ThisAndFollowing", Reach.Following);
            Add("Btn_WholeSeries", Reach.Series);
            _scope.Children.AddRange([Label("Rep_Scope"), chips]);
        }

        private static readonly (RepeatFreq Freq, string Name, string Unit)[] Patterns =
        [
            (RepeatFreq.None, "Rep_Never", ""), (RepeatFreq.Daily, "Rep_Daily", "Rep_UnitDays"), (RepeatFreq.Weekly, "Rep_Weekly", "Rep_UnitWeeks"),
            (RepeatFreq.Monthly, "Rep_Monthly", "Rep_UnitMonths"), (RepeatFreq.Yearly, "Rep_Yearly", "Rep_UnitYears"),
        ];

        private void FillRepeat()
        {
            _repeat.Children.Clear();
            if (!Draft.HasPattern) return;
            var (_, name, unit) = Patterns.First(p => p.Freq == Draft.Repeat);
            _repeat.Children.AddRange([Label("Fld_Repeats"), Choose(W["Fld_Repeats"], W[name], () =>
                Dialogs.List(App, W["Fld_Repeats"], Patterns.Select(p => (W[p.Name], (string?)null, p.Freq == Draft.Repeat, (Action)(() => { Draft.Repeat = p.Freq; FillRepeat(); })))))]);
            if (Draft.Repeat == RepeatFreq.None) return;

            var every = Count(W.Of("Rep_IntervalName", W[unit]), Draft.Every, number => Draft.Every = number);
            _repeat.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { K.Text(W["Rep_Every"]), every, K.Text(W[unit]) } });
            if (Draft.Repeat == RepeatFreq.Weekly) FillWeek();
            if (Draft.Repeat == RepeatFreq.Monthly) FillMonth();
            FillEnd();

            var shifts = Chips();
            foreach (var (shift, key) in new[] { (0, "Rep_ShiftKeep"), (1, "Rep_ShiftNext"), (-1, "Rep_ShiftBefore") })
                shifts.Children.Add(K.Chip(W[key], Draft.Shift == shift, () => { Draft.Shift = shift; FillRepeat(); }));
            _repeat.Children.AddRange([Label("Rep_OnDayOff"), shifts]);

            var extra = Chips();
            foreach (var day in Draft.Extra.Order().ToArray())
            {
                string date = DateFormatManager.Format(day);
                extra.Children.Add(K.Chip(date, false, () => { Draft.Extra.Remove(day); FillRepeat(); }, icon: "x", heard: W.Of("Rep_RemoveDate", date)));
            }
            extra.Children.Add(K.Chip(W["Btn_Add"], false, () =>
            {
                FillRepeat();
                Pickers.Date(App, W["Rep_AlsoOn"], Draft.Start.Date, day => { if (!Draft.Extra.Contains(day)) Draft.Extra.Add(day); FillRepeat(); });
            }, icon: "plus", heard: W["Rep_AddDate"]));
            _repeat.Children.AddRange([Label("Rep_AlsoOn"), extra]);
        }

        private void FillWeek()
        {
            var format = CultureInfo.CurrentCulture.DateTimeFormat;
            var days = new Grid { ColumnDefinitions = new("*,*,*,*,*,*,*"), ColumnSpacing = 4 };
            for (int i = 0; i < 7; i++)
            {
                var day = (DayOfWeek)(((int)WeekStartManager.FirstDay + i) % 7);
                var chip = K.Chip(format.GetShortestDayName(day), Draft.IsOn(day), () => { Draft.Toggle(day); FillRepeat(); }, heard: format.GetDayName(day));
                (chip.Padding, chip.HorizontalAlignment) = (default, HorizontalAlignment.Stretch);
                Grid.SetColumn(chip, i);
                days.Children.Add(chip);
            }
            bool onWorkdays = Enum.GetValues<DayOfWeek>().All(d => Draft.IsOn(d) == WorkSchedule.IsWorkday(d));
            var every = Chips();
            every.Children.Add(K.Chip(W["Rep_EveryWorkday"], onWorkdays, () => { Draft.SetDays(WorkSchedule.Days); FillRepeat(); }));
            _repeat.Children.AddRange([days, every]);
        }

        private void FillMonth()
        {
            string weekday = CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(Draft.Start.DayOfWeek);
            var chips = Chips();
            foreach (int week in Draft.MonthWeeks())
                chips.Children.Add(K.Chip(week == 0 ? W.Of("Rep_OnDay", Draft.Start.Day) : W.Of(week < 0 ? "Rep_OnLast" : "Rep_OnNth" + week, weekday), Draft.MonthWeek == week, () => { Draft.MonthWeek = week; FillRepeat(); }));
            _repeat.Children.Add(chips);
        }

        private void FillEnd()
        {
            void PickEnd() => Pickers.Date(App, W["Rep_EndOn"], Draft.Until ?? Draft.Start.Date, day => { (Draft.Ends, Draft.Until) = (RepeatEnd.On, day); FillRepeat(); });
            var chips = Chips();
            chips.Children.Add(K.Chip(W["Rep_EndNever"], Draft.Ends == RepeatEnd.Never, () => { Draft.Ends = RepeatEnd.Never; FillRepeat(); }));
            chips.Children.Add(K.Chip(W["Rep_EndAfter"], Draft.Ends == RepeatEnd.After, () => { Draft.Ends = RepeatEnd.After; FillRepeat(); }));
            // Until a date is chosen, it ends as it did before.
            chips.Children.Add(K.Chip(W["Rep_EndOn"], Draft.Ends == RepeatEnd.On, () => { FillRepeat(); PickEnd(); }));
            _repeat.Children.AddRange([Label("Rep_Ends"), chips]);
            if (Draft.Ends == RepeatEnd.After)
            {
                var count = Count(W["Rep_HintCount"], Draft.Count, number => Draft.Count = number);
                var hint = K.Text(W["Rep_HintCount"], 14, "MutedTextBrush");
                _repeat.Children.Add(new DockPanel { HorizontalSpacing = 10, Children = { count, hint } });
            }
            else if (Draft is { Ends: RepeatEnd.On, Until: { } until }) _repeat.Children.Add(Choose(W["Rep_EndOn"], DateFormatManager.Format(until), PickEnd));
        }

        // ---- Reminder ----

        private void FillReminder()
        {
            string Text(int? minutes) => Reminders.Label(minutes, Draft.AllDay, key => W[key["Str_".Length..]]);
            // An all-day one is always reminded of on the morning before. An imported lead is listed as it is.
            IEnumerable<int?> choices = Draft.AllDay ? [null, Draft.Reminder ?? 1440] : [null, .. Reminders.Choices.Append(Draft.Reminder ?? 0).Distinct().Order().Select(m => (int?)m)];
            _reminder.Child = Choose(W["Fld_Reminder"], Text(Draft.Reminder), () =>
                Dialogs.List(App, W["Fld_Reminder"], choices.Select(m => (Text(m), (string?)null, m == Draft.Reminder, (Action)(() => { Draft.Reminder = m; FillReminder(); })))));
        }

        // ---- What came with an invitation ----

        private void ShowMeeting(StackPanel to, MeetingInfo meeting)
        {
            to.Children.Add(Label("Fld_Meeting"));
            static string Who(string name, string address) => name.Length > 0 ? name : address;
            if (meeting.OrganizerAddress.Length > 0) to.Children.Add(K.Text(W.Of("Meet_Organizer", Who(meeting.OrganizerName, meeting.OrganizerAddress)), 15));
            foreach (var one in meeting.Attendees)
            {
                string reply = W["Meet_" + (one.Reply == MeetingReply.NeedsAction ? "NoReply" : one.Reply.ToString())];
                to.Children.Add(K.Text(Who(one.Name, one.Address) + ", " + reply, 15));
            }
            if (meeting.Private) to.Children.Add(K.Text(W["Meet_Private"], 14, "MutedTextBrush"));
            if (meeting.Link is not { } link) return;
            // Where it leads is said before it is tapped.
            to.Children.Add(K.Text(W.Of("Meet_JoinOpens", new Uri(link).Host), 14, "MutedTextBrush"));
            to.Children.Add(K.Primary(W["Meet_Join"], () => TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(link))));
        }

        // ---- The ways out ----

        private void Save()
        {
            if (Draft.Save() is { } problem) { _wrong.Say(W.Find("Str_" + problem) ?? problem); return; }
            var saved = Draft.Saved!;
            string said = W.Of(Draft.IsNew ? "Status_Added" : "Status_Saved", saved.Title);
            var overlaps = App.Store.Overlapping(saved);
            if (overlaps.Count > 0)
            {
                string first = App.Calendar.TitleOf(overlaps[0]);
                said += (said[^1] == '.' ? " " : ". ") + (overlaps.Count == 1 ? W.Of("Status_Overlaps", first) : W.Of("Status_OverlapsMore", first, overlaps.Count - 1));
            }
            App.Close(this);
            App.Calendar.Show(App.Calendar.Kind, saved.Start.Date);
            App.Toast(said);
        }

        private async Task Delete()
        {
            string title = Draft.Original!.Title;
            string detail = !Draft.IsOneOfMany ? "Dlg_DeleteDetail" : Draft.Reach switch { Reach.Series => "Dlg_DeleteSeriesDetail", Reach.Following => "Dlg_DeleteFollowingDetail", _ => "Dlg_DeleteOneDateDetail" };
            if (!await Dialogs.Ask(App, W.Of("Dlg_DeleteMsg", title), W[detail], W["Btn_Delete"])) return;
            if (Draft.Delete() is { } problem) { _wrong.Say(problem); return; }
            App.Close(this);
            App.Calendar.Refresh();
            App.Toast(W.Of("Status_Deleted", title));
        }

        internal override void Leave()
        {
            if (!Draft.HasChanges) { base.Leave(); return; }
            Dialogs.Choose(App, W["Dlg_UnsavedDraftHead"], W["Dlg_DiscardDraftBody"],
                (W["Btn_KeepEditing"], "MutedTextBrush", () => { }), (W["Btn_Discard"], "WarnBrush", () => App.Close(this)), (W["Btn_Save"], "PrimaryBrush", Save));
        }
    }
}

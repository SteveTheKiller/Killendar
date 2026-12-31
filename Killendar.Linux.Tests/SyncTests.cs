using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using KillerFamily.Sync;
using Killendar.Controls;
using Killendar.Features;
using Killendar.Models;
using Killendar.Services;
using Killendar.Shell;
using Xunit;
using PasswordBox = KillerFamily.Compat.PasswordBox;

namespace Killendar.Linux.Tests
{
    /// <summary>
    /// Sync in the app's own window: its sign in the title bar, the sync window behind it, and what the calendar and the
    /// appointment panel do when something arrives. The other computer is only a calendar file with a folder between the two.
    /// </summary>
    public sealed class SyncTests
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;
        private static T Field<T>(MainWindow window, string name) => (T)typeof(MainWindow).GetField(name, Inside)!.GetValue(window)!;
        private static string T(string key, params object[] with) => string.Format(LocaleManager.Loc(key), with);

        private sealed class Secrets : ISyncSecrets
        {
            private readonly Dictionary<string, byte[]> _kept = [];
            public byte[]? Load(string name) => _kept.GetValueOrDefault(name);
            public void Save(string name, byte[]? secret) { if (secret == null) _kept.Remove(name); else _kept[name] = secret; }
        }
        private static SyncMeans Over(string folder) => new(new Secrets(), door => [new SyncFolder(new SyncDisk(folder), door) { Pause = TimeSpan.FromMilliseconds(100) }], _ => SyncFolder.ForBoxes(new SyncDisk(folder)));
        /// <summary>Twenty times faster than in the app.</summary>
        private static void Hurry(CalendarSync sync)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            sync.Host.Pause = (time, stop) => Task.Delay(time / 20, stop);
            sync.Host.Opening = l => { l.Pause = sync.Host.Pause; l.Clock = () => clock.Elapsed * 20; };
        }

        private static IEnumerable<string> Reads(Control from) => from.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => (t.Inlines is { Count: > 0 } runs ? runs.Text : t.Text) ?? "");
        private static Button? ButtonOf(Control from, string text) => from.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible && (AutomationProperties.GetName(b) == text || Equals(b.Content, text) || b.Content is TextBlock t && t.Text == text));
        private static void Press(Control from, string text)
        {
            var button = ButtonOf(from, text);
            Assert.True(button is { IsEffectivelyEnabled: true }, $"\"{text}\" can't be pressed.\n{string.Join("\n", Reads(from))}");
            button!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        private static async Task Sees(Control from, string text) { try { await RealWindow.Until(() => Reads(from).Contains(text), text); } catch (TimeoutException) { Assert.Fail($"It doesn't say \"{text}\".\n{string.Join("\n", Reads(from))}"); } }

        /// <summary>Clicks the sign, does something in the sync window, and closes it.</summary>
        private static async Task InTheSyncWindow(RealWindow real, Func<SyncDialog, Task> what)
        {
            Exception? wrong = null;
            Dispatcher.UIThread.Post(async () =>
            {
                SyncDialog? box = null;
                try
                {
                    await RealWindow.Until(() => (box = real.Window.OwnedWindows.OfType<SyncDialog>().FirstOrDefault(d => d.IsVisible)) != null, "the sync window");
                    await RealWindow.Until(() => ((Control)box!.Content!).Opacity == 1, "it to fade in");
                    await what(box!);
                }
                catch (Exception ex) { wrong = ex; }
                box?.Close();
            });
            real.Named<Button>("SyncButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));   // until it's closed
            await RealWindow.Until(() => !real.Window.OwnedWindows.OfType<SyncDialog>().Any(), "it to close");
            if (wrong != null) throw new InvalidOperationException(wrong.Message, wrong);
        }

        /// <summary>
        /// Each row of buttons is one row, and no word or button is cut, in 98SE too because its letters are others. The pages are
        /// put up one by one with something to show, since only a few of them come by here. Killendar.Tests goes through them for real.
        /// </summary>
        private static void EveryPageHasRoomInEveryLanguage(SyncDialog box)
        {
            const BindingFlags Own = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            object? Call(string name, params object?[] with) => typeof(SyncDialog).GetMethods(Own).Single(m => m.Name == name && m.GetParameters() is var p && p.Length == with.Length && (name != "Push" || p[1].ParameterType == typeof(Action))).Invoke(box, with);
            var desk = (SyncDesk)typeof(SyncDialog).GetField("_desk", Inside)!.GetValue(box)!;
            var app = (SyncDialogApp)typeof(SyncDialog).GetField("_app", Inside)!.GetValue(box)!; var places = app.Places;
            void Has(string what, object? value) => typeof(SyncDesk).GetProperty(what)!.SetValue(desk, value);
            var fresh = typeof(SyncDesk).GetField("_fresh", Inside)!;
            var (page, language, theme) = (desk.Page, LocaleManager.Current, ThemeManager.Current);
            var tight = new SortedSet<string>(StringComparer.Ordinal); int rows = 0;
            Has("Card", new SyncCard("Laptop", "Work", 12)); Has("Leaving", desk.Status!.Devices.Single(d => !d.IsMe)); fresh.SetValue(desk, SyncCode.Make(SyncCodeKind.Recovery));
            try
            {
                foreach (Theme look in new[] { Theme.SE98, Theme.Dark })
                {
                    ThemeManager.Apply(look);
                    foreach (Locale spoken in Enum.GetValues<Locale>())
                    {
                        LocaleManager.Apply(spoken);
                        app.Places = [(T("Str_Sync_Backups"), places[0].Open)];   // the app says it as it opens the window
                        foreach (SyncPage shown in Enum.GetValues<SyncPage>())
                        {
                            Has("Page", shown); typeof(SyncDialog).GetField("_shown", Inside)!.SetValue(box, null); Call("Show");
                            // These two need more than a test can hand over, but their buttons are known.
                            var add = Call("Push", T(shown == SyncPage.Decide ? "Str_Sync_JoinThem" : "Str_Btn_Add"), new Action(() => { }), true, false);
                            var foot = (Panel)typeof(SyncDialog).GetField("_foot", Inside)!.GetValue(box)!;
                            if (shown is SyncPage.Decide or SyncPage.Offered) foot.Children.Clear();
                            if (shown == SyncPage.Decide) Call("Foot", new object?[] { new[] { Call("BackButton"), add }.Cast<Button?>().ToArray() });
                            if (shown == SyncPage.Offered) Call("Foot", new object?[] { new[] { Call("Push", T("Str_Sync_NotNow"), new Action(() => { }), false, false), Call("Push", T("Str_Btn_No"), new Action(() => { }), false, false), add }.Cast<Button?>().ToArray() });
                            foreach (var tick in box.GetVisualDescendants().OfType<CheckBox>().ToArray()) tick.IsChecked = true;
                            box.UpdateLayout();
                            foreach (string what in Tight(box, ref rows)) tight.Add($"{shown}, {spoken}, {look}, {what}");
                        }
                    }
                }
            }
            finally
            {
                ThemeManager.Apply(theme); LocaleManager.Apply(language); app.Places = places; Has("Card", null); Has("Leaving", null); fresh.SetValue(desk, null);
                Has("Page", page); typeof(SyncDialog).GetField("_shown", Inside)!.SetValue(box, null); Call("Show"); RealWindow.Settle();
            }
            Assert.True(rows > 1000, $"only {rows} rows of buttons were looked at");
            Assert.True(tight.Count == 0, $"{tight.Count} times something has no room:\n" + string.Join("\n", tight));
        }

        private static List<string> Tight(Control all, ref int rows)
        {
            var tight = new List<string>();
            // Chinese and Japanese go on in the next line after any letter, and here Korean does too. Thai has no spaces between its
            // words, so its texts say with U+200B where a line may end.
            bool anywhere = LocaleManager.LanguageTag is "ja-JP" or "ko-KR" or "zh-CN" or "zh-TW";
            foreach (var part in all.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).ToArray())
            {
                if (part is WrapPanel row && row.Children.Where(b => b.IsVisible).ToArray() is { Length: > 0 } buttons)
                {
                    rows++;
                    if (buttons.Select(b => Math.Round(b.Bounds.Y)).Distinct().Count() > 1) tight.Add("more than one row: " + string.Join(", ", buttons.Select(AutomationProperties.GetName)));
                }
                if (part is Button && (part.DesiredSize.Width - part.Margin.Left - part.Margin.Right > part.Bounds.Width + 1 || part.DesiredSize.Height - part.Margin.Top - part.Margin.Bottom > part.Bounds.Height + 1)) tight.Add($"a button is cut: {AutomationProperties.GetName(part)}, {part.DesiredSize} in {part.Bounds.Size}");
                if (part is not TextBlock { Text: { Length: > 0 } words } text || text is KillerFamily.Accessibility.Glyph) continue;
                var lines = text.TextLayout.TextLines;
                if (text.TextLayout.WidthIncludingTrailingWhitespace > text.Bounds.Width + 1 && lines.Count == 1 || lines.Any(l => l.HasCollapsed)) tight.Add($"cut: \"{words}\"");
                if (!anywhere) foreach (var line in lines.Skip(1)) if (line.Length > 0 && line.FirstTextSourceIndex is var at && at > 0 && at < words.Length && !char.IsWhiteSpace(words[at - 1]) && words[at - 1] is not ('-' or '/' or '\u200B')) tight.Add($"a word is broken: \"{words}\"");
            }
            return tight;
        }

        /// <summary>The page has the recovery code on it, so it never goes to a printer before somebody has seen which one.</summary>
        private static async Task OnePrinterIsAskedAboutToo(SyncDialog box)
        {
            var only = new System.Printing.PrintQueue("Office");
            // The app asks again after each look, and this computer has no such printer.
            void Connect() => typeof(System.Printing.LocalPrintServer).GetField("_known", BindingFlags.Static | BindingFlags.NonPublic)!
                .SetValue(null, Task.FromResult((new List<System.Printing.PrintQueue> { only }, (System.Printing.PrintQueue?)only)));
            Connect(); Press(box, T("Str_Sync_Print"));
            var open = KillerFamily.Compat.ContextMenu.OpenNow;
            await RealWindow.Until(() => open.Any(m => m.Items.OfType<MenuItem>().Any(i => Equals(i.Header, "Office"))), "the printer's name");
            open.First(m => m.Items.OfType<MenuItem>().Any(i => Equals(i.Header, "Office"))).IsOpen = false;

            // With the mouse, a second click on the button closes the list, and a third opens it with each printer in it once.
            foreach (bool shown in new[] { true, false, true })
            {
                await Task.Delay(400); RealWindow.Settle(); Connect();
                var button =ButtonOf(box, T("Str_Sync_Print"))!; var top = TopLevel.GetTopLevel(button)!; var at = button.TranslatePoint(new Rect(button.Bounds.Size).Center, top)!.Value;
                top.MouseMove(at); top.MouseDown(at, Avalonia.Input.MouseButton.Left); top.MouseUp(at, Avalonia.Input.MouseButton.Left);
                await Task.Delay(400); RealWindow.Settle();
                Assert.Equal(shown ? 1 : 0, open.Where(m => m.IsOpen).SelectMany(m => m.Items.OfType<MenuItem>()).Count(i => Equals(i.Header, "Office")));
            }
            foreach (var menu in open.Where(m => m.IsOpen).ToList()) menu.IsOpen = false;
        }

        /// <summary>Backups and Update close the sync window. What they open comes up once that has faded, and has the keyboard.</summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public Task WhatFollowsTheSyncWindowOpensAfterItsFade(bool backup) => RealWindow.Run(async real =>
        {
            SyncDialog? sync = null; bool faded = false, shown = false, together = false;
            var card = real.Named<Grid>("AboutOverlay");
            var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
            watch.Tick += (_, _) =>
            {
                if (sync is { IsVisible: true, Opacity: < 1 }) faded = true;
                var next = real.Window.OwnedWindows.OfType<KillendarsDialog>().FirstOrDefault(d => d.IsVisible);
                if (shown || (backup ? next == null : !card.IsVisible)) return;
                shown = true; together = sync!.IsVisible; next?.Close();
            };
            watch.Start();
            try
            {
                await InTheSyncWindow(real, box =>
                {
                    sync = box;
                    var app = (SyncDialogApp)typeof(SyncDialog).GetField("_app", Inside)!.GetValue(box)!;
                    Assert.Equal("Backups", app.Places[0].Button);
                    typeof(SyncDialog).GetMethod("CloseThen", Inside)!.Invoke(box, [backup ? app.Places[0].Open : app.Update]);
                    return Task.CompletedTask;
                });
                await RealWindow.Until(() => shown, "what comes next");
                Assert.True(faded); Assert.False(together);
            }
            finally
            {
                watch.Stop();
                if (card.IsVisible) typeof(MainWindow).GetMethod("AboutClose_Click", Inside)!.Invoke(real.Window, [real.Window, new RoutedEventArgs()]);
                await RealWindow.Until(() => !card.IsVisible && !real.Window.OwnedWindows.OfType<KillendarsDialog>().Any(), "it to close");
            }
        });

        [Fact]
        public Task TheSignInTheTitleBarOpensTheSyncWindow() => RealWindow.Run(async real =>
        {
            var sign = real.Named<Button>("SyncButton");
            await RealWindow.Until(() => sign.IsVisible && ((Control)sign.Content!).Opacity == 0.55, "the sign"); Assert.Equal(1, sign.Opacity);
            Assert.Equal(T("Str_Sync_Title") + ". " + T("Str_Sync_Off"), AutomationProperties.GetName(sign));
            // As the language menu does it.
            var before = LocaleManager.Current; void Speak(Locale language) { LocaleManager.Apply(language); typeof(MainWindow).GetMethod("RelocalizeDynamicUi", Inside)!.Invoke(real.Window, null); }
            try { Speak(Locale.De); Assert.Equal("Synchronisierung. " + T("Str_Sync_Off"), AutomationProperties.GetName(sign)); }
            finally { Speak(before); }
            real.Shoot("sync-0-title-bar");
            // The other half of the button with the calendar's name: cut like it, and whole.
            Rect Of(Control part) => new(part.TranslatePoint(default, real.Window)!.Value, part.Bounds.Size);
            Rect half = Of(sign.GetVisualDescendants().OfType<Killendar.Controls.CutFace>().Single()), icon = Of(sign.GetVisualDescendants().OfType<KillerFamily.Controls.CutIcon>().Single());
            Rect name = Of(real.Named<Button>("KillendarsButton").GetVisualDescendants().OfType<Killendar.Controls.CutFace>().First());
            Assert.True(icon.Width > 8 && half.Contains(icon), $"its icon {icon} is not on {half}");
            Assert.Equal((name.Top, name.Bottom), (half.Top, half.Bottom));
            Assert.InRange(half.Left - name.Right, 0, 4);

            await InTheSyncWindow(real, async box =>
            {
                await Sees(box, T("Str_Sync_OffHead")); RealWindow.Shoot(box, "sync-1-off");
                Assert.Equal(Environment.MachineName, box.GetVisualDescendants().OfType<TextBox>().Single().Text);
                // Its headings are in Killer Sans, as on the phone. Only the app's name on top is lettered by hand.
                var head = box.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == T("Str_Sync_OffHead"));
                Assert.StartsWith("Killer Sans", head.FontFamily.FamilyNames.PrimaryFamilyName);
            });
        });

        [Theory]
        [InlineData(400, 1.0)]
        [InlineData(400, 2.0)]
        public Task ATallerPageStaysInTheMiddleAndItsTitleBarOnTheScreen(int above, double scale) => RealWindow.Run(real => InTheSyncWindow(real, async box =>
        {
            await Sees(box, T("Str_Sync_OffHead")); box.SetRenderScaling(scale); RealWindow.Settle();
            var page = box.GetVisualDescendants().OfType<TextBox>().Single();
            async Task<(double Top, double Height)> Taller(int start, double to)
            {
                page.Height = 40; RealWindow.Settle(); await Task.Delay(50); RealWindow.Settle();
                box.Top = start; double before = box.Bounds.Height; page.Height = 40 + to; RealWindow.Settle(); await Task.Delay(50); RealWindow.Settle();
                Assert.Equal(before + to, box.Bounds.Height, 1.0); return (box.Top, box.Bounds.Height);
            }
            Assert.Equal(real.Window.Top + above - 100 * scale / 2, (await Taller((int)real.Window.Top + above, 100)).Top, 1.0);
            // There isn't room above it for half of that.
            Assert.Equal(real.Window.Top, (await Taller((int)real.Window.Top + 20, 100)).Top, 1.0);
        }));

        /// <summary>With the pages that come later, too: they change the height of a window that is already scaled.</summary>
        [Fact]
        public Task TheSyncWindowFollowsTheAppSize() => RealWindow.Run(async real =>
        {
            double before = KillerFamily.Windowing.DialogScale.Of(real.Window);
            async Task<(Size First, Size Taller)> At(double scale)
            {
                KillerFamily.Windowing.DialogScale.SetAppSize(real.Window, scale); Size first = default, taller = default;
                await InTheSyncWindow(real, async box =>
                {
                    await Sees(box, T("Str_Sync_OffHead")); first = box.ClientSize; RealWindow.Shoot(box, "sync-size-" + scale * 100);
                    box.GetVisualDescendants().OfType<TextBox>().Single().Height = 90; RealWindow.Settle(); await Task.Delay(50); RealWindow.Settle(); taller = box.ClientSize;
                });
                return (first, taller);
            }
            try
            {
                var plain = await At(1); var large = await At(1.5);
                Assert.Equal(plain.First.Width * 1.5, large.First.Width, 2.0); Assert.Equal(plain.First.Height * 1.5, large.First.Height, 2.0);
                Assert.True(plain.Taller.Height > plain.First.Height + 20); Assert.Equal(plain.Taller.Height * 1.5, large.Taller.Height, 2.0);
            }
            finally { KillerFamily.Windowing.DialogScale.SetAppSize(real.Window, before); }
        });

        /// <summary>After a yes to a calendar that another device offers.</summary>
        [Fact]
        public Task AnOfferedCalendarOpensAsOneOfItsOwn() => RealWindow.Run(real =>
        {
            var store = Field<EventStore>(real.Window, "_store"); var security = Field<SecurityController>(real.Window, "_security"); string before = EventStore.ActiveFile;
            Assert.True(security.OpenOffered("Band: 2/3")); Assert.Equal("Band 23.kcal", EventStore.ActiveFile); Assert.True(store.IsOpen); Assert.Empty(store.Events);
            Assert.True(security.OpenOffered("??")); Assert.Equal("Killendar", store.DisplayName.Split('-')[0]);
            Assert.Contains(before, EventStore.ListKillendars());
            return Task.CompletedTask;
        });

        [Fact]
        public Task WhatArrivesFromAnotherComputerIsShown() => RealWindow.Run(async real =>
        {
            string root = Path.Combine(Path.GetTempPath(), "killendar-sync-" + Guid.NewGuid().ToString("N")), shared = Path.Combine(root, "shared"); Directory.CreateDirectory(shared);
            var store = Field<EventStore>(real.Window, "_store"); var editor = Field<AppointmentEditor>(real.Window, "_appointments"); var security = Field<SecurityController>(real.Window, "_security"); var sign =real.Named<Button>("SyncButton");
            real.Window.UseSync(Over(shared)); Hurry(Field<CalendarSync>(real.Window, "_sync")); string file = store.FilePath;

            var there = new EventStore(); using var theirs = new CalendarSync(there, Over(shared), (work, stop) => Dispatcher.UIThread.InvokeAsync(work, DispatcherPriority.Background, stop).GetTask());
            Hurry(theirs); there.Open(Path.Combine(root, "Work.kcal"), null); var desk = theirs.Desk("Laptop");
            var tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) }; tick.Tick += async (_, _) => await desk.Tick(); tick.Start();
            var day = DateTime.Today.AddDays(1).AddHours(9);
            var mine = new CalendarEvent { Title = "Made here", Start = day, End = day.AddHours(1) }; store.Add(mine);
            try
            {
                await InTheSyncWindow(real, async box =>
                {
                    // It comes once sync has looked at the calendar that was just handed over.
                    try { await RealWindow.Until(() => ButtonOf(box, T("Str_Sync_TurnOn")) is { IsEffectivelyEnabled: true }, "the button"); } catch (TimeoutException) { }
                    Press(box, T("Str_Sync_TurnOn")); await Sees(box, T("Str_Sync_InviteHead"));
                    await RealWindow.Until(() => Reads(box).Any(t => SyncCode.Read(t) != null), "the code"); RealWindow.Shoot(box, "sync-2-invite");
                    string code = Reads(box).First(t => SyncCode.Read(t) != null);
                    desk.Open(SyncPage.Enter); await desk.Enter(code); Assert.Equal(store.DisplayName, desk.Card?.Name); await desk.Join();
                    await Sees(box, T("Str_Sync_GuestHead", "Laptop")); RealWindow.Shoot(box, "sync-3-guest"); Press(box, T("Str_Btn_Add"));
                    await Sees(box, T("Str_Sync_CodeHead")); RealWindow.Shoot(box, "sync-4-code");
                    await OnePrinterIsAskedAboutToo(box);
                    // The sign has its triangle now, so it also says why.
                    await RealWindow.Until(() => AutomationProperties.GetName(sign) == T("Str_Sync_Title") + ". " + T("Str_Sync_UpToDate") + " " + T("Str_Sync_CodeNotSaved") && ((TextBlock)sign.Content!).Text == "\uE7BA", "the sign to say what's missing");
                    Assert.Equal(MainWindow.WithShortcut(T("Str_Sync_Title"), "Str_Sync_Title") + "\n" + T("Str_Sync_UpToDate") + "\n" + T("Str_Sync_CodeNotSaved"), ToolTip.GetTip(sign)); Press(box, T("Str_Sync_CodeSaved"));
                    await Sees(box, T("Str_Sync_UpToDate")); await RealWindow.Until(() => there.GetById(mine.Id) != null, "the appointments to get there"); RealWindow.Shoot(box, "sync-5-status"); EveryPageHasRoomInEveryLanguage(box);
                });
                await RealWindow.Until(() => AutomationProperties.GetName(sign)!.EndsWith(T("Str_Sync_UpToDate"), StringComparison.Ordinal), "the sign"); Assert.Equal(1, ((Control)sign.Content!).Opacity);

                // Open,and nobody has typed anything.
                Assert.True(editor.Load(store.GetById(mine.Id)!));
                var changed = there.GetById(mine.Id)!.Clone(); changed.Title = "Changed there"; there.Update(changed);
                await RealWindow.Until(() => ((IAppointmentView)real.Window).FieldTitle == "Changed there", "the panel to show it");
                real.Shoot("sync-6-arrived");
                Assert.Contains("Changed there", Reads(real.Window)); Assert.False(editor.HasUnsavedChanges);

                // With typing in it, the change waits, and it's there as soon as the panel closes.
                ((IAppointmentView)real.Window).FieldLocation = "Typing";
                changed = there.GetById(mine.Id)!.Clone(); changed.Title = "Changed again"; there.Update(changed);
                there.Add(new CalendarEvent { Title = "Something else", Start = day.AddHours(2), End = day.AddHours(3) });
                await RealWindow.Until(() => store.Events.Any(e => e.Title == "Something else"), "the other one");
                Assert.Equal("Changed there", store.GetById(mine.Id)!.Title); Assert.Equal("Typing", ((IAppointmentView)real.Window).FieldLocation);
                ((IAppointmentView)real.Window).ClosePanel();
                await RealWindow.Until(() => store.GetById(mine.Id)!.Title == "Changed again", "what waited");

                // A category that's made there can be picked here.
                Assert.True(there.AddCategory("From there", "#50AEE8"));
                await RealWindow.Until(() => real.Named<Panel>("FieldCategories").Children.OfType<Avalonia.Controls.Primitives.ToggleButton>().Any(c => Equals(c.Content, "From there")), "the category");

                // Locked: the sign counts, says nothing else, and asks for the password.
                store.SetPassword("opensesame"); await RealWindow.Until(() => AutomationProperties.GetName(sign)!.EndsWith(T("Str_Sync_UpToDate"), StringComparison.Ordinal), "sync with the password");
                Assert.True(security.Lock());
                there.Add(new CalendarEvent { Title = "While locked", Start = day.AddHours(4), End = day.AddHours(5) });
                await RealWindow.Until(() => AutomationProperties.GetName(sign) == T("Str_Sync_Title") + ". " + T("Str_Sync_Locked", 1), "the count"); real.Shoot("sync-7-locked");
                var asked = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
                asked.Tick += (_, _) =>
                {
                    if (real.Window.OwnedWindows.OfType<PasswordDialog>().FirstOrDefault(d => d.IsVisible) is not { } prompt) return;
                    asked.Stop(); prompt.GetVisualDescendants().OfType<PasswordBox>().First(b => b.Name == "PwBox").Password = "opensesame"; Press(prompt, T("Str_Btn_Unlock"));
                };
                asked.Start(); sign.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                try { await RealWindow.Until(() => !security.IsLocked, "the password"); } finally { asked.Stop(); }
                await RealWindow.Until(() => store.Events.Any(e => e.Title == "While locked"), "what came while it was locked");
            }
            finally
            {
                if (security.IsLocked) { store.Open(file, "opensesame");typeof(SecurityController).GetMethod("EndLock", Inside)!.Invoke(security, null); }
                if (store.HasPassword) { store.SetPassword(null); security.ForgetPassword(); security.RefreshLockState(); }
                tick.Stop(); editor.Clear(); desk.Dispose(); there.Close();
                using (var off = Field<CalendarSync>(real.Window, "_sync").Desk("Here")) await off.TurnOff();
                foreach (var e in store.Events.Where(e => e.Title is "Changed again" or "Changed there" or "Made here" or "Something else" or "While locked").ToArray()) store.Delete(e.Id);
                store.DeleteCategory("From there"); real.Window.UseSync(Over(shared));
                await RealWindow.Until(() => AutomationProperties.GetName(sign)!.EndsWith(T("Str_Sync_Off"), StringComparison.Ordinal), "sync to be off"); await theirs.Host.Ended;
                Directory.Delete(root, true);
            }
        });
    }
}

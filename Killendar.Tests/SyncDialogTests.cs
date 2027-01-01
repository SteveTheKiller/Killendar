using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using KillerFamily.Accessibility;
using KillerFamily.Sync;
using Killendar.Controls;
using Killendar.Models;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>
    /// Two computers with a real calendar file each and a real folder between them, and somebody who has nothing but the buttons of
    /// the sync window. The window is made, but never shown. With KILLENDAR_SYNC_SHOTS set to a folder, each page is drawn there.
    /// </summary>
    [Collection("Calendar settings")]
    public sealed class SyncDialogTests
    {
        [Theory]
        [InlineData("setup")]
        [InlineData("both")]
        [InlineData("backup")]
        [InlineData("deleted")]
        [InlineData("second")]
        [InlineData("keys")]
        public void The_window_leads_through_everything(string part) => ScratchUiProcess.Run(typeof(SyncDialogFixture), part + "|" + Environment.GetEnvironmentVariable("KILLENDAR_SYNC_SHOTS"));

        [Fact]
        public void Every_language_has_every_text_that_sync_asks_for_with_the_same_places_in_it()
        {
            var all = SyncSentences.Keys.Concat(SyncDesk.Keys).Concat(SyncDialog.Keys).Concat(SyncSheet.Keys.Select(k => new KeyValuePair<string, int>(k, 0)))
                .Concat([new("Str_Sync_Locked", 1), new("Str_Sync_NoPassword", 0)]).ToArray(); Assert.Equal(all.Length, all.Select(k => k.Key).Distinct().Count());
            var files = Directory.GetFiles(Path.Combine(KitTestHost.Root(), "Strings"), "*.xaml"); Assert.Equal(30, files.Length); var wrong = new List<string>();
            foreach (string file in files)
            {
                XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml"; string language = Path.GetFileNameWithoutExtension(file);
                var texts = XDocument.Load(file).Root!.Elements().Where(e => e.Attribute(x + "Key") != null).ToDictionary(e => e.Attribute(x + "Key")!.Value, e => e.Value);
                foreach (var (key, with) in all.Select(k => (k.Key, k.Value)))
                    if (!texts.TryGetValue(key, out string text)) wrong.Add($"{language}: {key} is missing");
                    else if (Enumerable.Range(0, 4).Any(i => text.Contains("{" + i + "}") != i < with)) wrong.Add($"{language}: {key}: {text}");
            }
            // "Turn off" and "Close" are the same word in some languages, and both are on the status page.
            string[] buttons = ["Str_Sys_Close", .. new[] { "Backups", "TurnOff", "AddDevice", "NewCode", "RemoveDevice", "EnterCode", "ActDecide", "ActPutBack", "ActKeep", "ActShow", "ActStop", "ActAgain" }.Select(b => "Str_Sync_" + b)];
            foreach (string file in files)
                foreach (var same in XDocument.Load(file).Root!.Elements().Where(e => buttons.Contains(e.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value)).GroupBy(e => e.Value.Trim()).Where(g => g.Count() > 1))
                    wrong.Add($"{Path.GetFileNameWithoutExtension(file)}: more than one button says \"{same.Key}\"");
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
        }
    }

    public sealed class SyncDialogFixture
    {
        private string _root = "", _shots = "", _part = "";

        public void Run(string what)
        {
            _part = what.Split('|')[0]; _shots = what.Split('|')[1]; _root = Path.Combine(TestScratch.Root, "sync-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(Path.Combine(_root, "shared"));
            KitTestHost.Themed(_ =>
            {
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext()); ThemeManager.Apply(Theme.Dark);
                try { switch (_part) { case "setup": Setup(); break; case "both": Both(); break; case "backup": Backup(); break; case "second": Second(); break; case "keys": Keys(); break; default: Deleted(); break; } }
                finally { foreach (var pc in _all) pc.Dispose(); }
            }, seconds: 110);   // each page is laid out in every language
            Directory.Delete(_root, true);
            Assert.True(_tight.Count == 0, $"{_tight.Count} times something has no room:\n" + string.Join("\n", _tight));
        }

        private readonly List<Pc> _all = [];
        /// <summary>One for each calendar. Without them everybody meets in the folder.</summary>
        private readonly Dictionary<string, PretendServer> _servers = [];
        private Pc Add(string name, params string[] titles) { var pc = new Pc(_root, name, titles, _part is "second" or "keys" ? _servers : null, _part == "keys"); _all.Add(pc); Until(() => pc.Sync.Host.IsOff, () => pc.Says); return pc; }

        private sealed class Pc : IDisposable
        {
            internal readonly EventStore Store = new(); internal readonly CalendarSync Sync; internal string File; private readonly string _name; private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(100) };
            internal SyncDialog Window = null!; internal SyncDesk Desk = null!; internal bool IsClosed; internal string Opened = ""; internal Action? Bare;
            /// <summary>A desktop without a key ring.</summary>
            private sealed class NoRing : ISyncSeal { public byte[]? Seal(byte[] secret, byte[] what) => null; public byte[] Open(byte[] bytes, byte[] what) => throw new SyncSecretsException("no ring"); }
            internal readonly string Vault;
            internal Pc(string root, string name, string[] titles, Dictionary<string, PretendServer>? servers, bool vault)
            {
                Vault = Path.Combine(root, name, "vault"); ISyncSecrets secrets = vault ? new SyncVault(Vault, new NoRing()) : new SyncedCalendars.Secrets();
                ISyncPlace Way(SyncDoor door, SyncFolder folder)
                {
                    if (servers == null) return folder; string copy = BitConverter.ToString(door.Copy);
                    lock (servers) { if (!servers.TryGetValue(copy, out var one)) servers[copy] = one = new PretendServer(); return one.For(folder); }
                }
                _name = name; File = Path.Combine(root, name, "Work.kcal"); string shared = Path.Combine(root, "shared"); var window = Dispatcher.CurrentDispatcher;
                var means = new SyncMeans(secrets, door => [Way(door, new SyncFolder(new SyncDisk(shared), door) { Pause = TimeSpan.FromMilliseconds(100) })], _ => SyncFolder.ForBoxes(new SyncDisk(shared))) { TakesOffers = true };
                Sync = new CalendarSync(Store, means, (work, stop) => window.InvokeAsync(work, DispatcherPriority.Normal, stop).Task);
                var clock = Stopwatch.StartNew(); Sync.Host.Pause = (time, stop) => Task.Delay(TimeSpan.FromTicks(time.Ticks / 20), stop);
                Sync.Host.Opening = l => { l.Pause = Sync.Host.Pause; l.Clock = () => TimeSpan.FromTicks(clock.Elapsed.Ticks * 20); };
                Store.Open(File, null); foreach (string title in titles) Write(title); _tick.Tick += async (_, _) => await Desk.Tick(); Sit(); _tick.Start();
            }
            internal void Sit()
            {
                Desk = Sync.Desk(_name); IsClosed = false; Desk.NewFile = title => { Open(title); return Task.FromResult(true); }; 
                Window = Another(); Window.Closed += (_, _) => IsClosed = true;
            }
            /// <summary>The window as the app opens it in the language of the moment, at the page where the desk is.</summary>
            internal SyncDialog Another() => new(null, Sync.Host, Desk, new SyncDialogApp(new SyncWriter(LocaleManager.Loc, (d, time) => time ? DateFormatManager.Format(d) + " " + DateFormatManager.Time(d) : DateFormatManager.Format(d), SyncWriter.InBytes))
                { Unprotected = () => Bare == null ? null : (T("Str_Sync_NoPassword"), T("Str_Btn_Encrypt"), Bare), Places = [(LocaleManager.Loc("Str_Sync_Backups"), () => Opened = "backups")], Update = () => Opened = "update" });
            internal void Open(string title) { Store.Close(); File = Path.Combine(Path.GetDirectoryName(File)!, title + ".kcal"); Store.Open(File, null); }
            /// <summary>Another calendar, and the sync window for it.</summary>
            internal void Turn(string title) { Store.Close(); Until(() => IsClosed, () => "a closed calendar has no sync window"); Open(title); Sit(); }
            internal void Write(string title) { var at = DateTime.Today.AddDays(1).AddHours(9); Store.Add(new CalendarEvent { Title = title, Start = at, End = at.AddHours(1) }); }
            internal string Titles => string.Join(" ", Store.Events.Select(e => e.Title).OrderBy(t => t, StringComparer.Ordinal));
            internal string Says => $"{_name}: {Desk.Page}, {Desk.Message?.Key}, {Sync.Host.Say().Headline.Key}, {Sync.Host.Loop?.Broke}, {Titles}";
            public void Dispose() { _tick.Stop(); if (!IsClosed) Desk.Dispose(); Sync.Dispose(); Store.Close(); var ended = Sync.Host.Ended; Until(() => ended.IsCompleted, () => "it doesn't end"); }
        }

        // ---- somebody at the window ----

        private static void Until(Func<bool> so, Func<string> but)
        {
            var time = Stopwatch.StartNew();
            while (!so()) { if (time.Elapsed.TotalSeconds > 12) throw new TimeoutException(but()); var frame = new DispatcherFrame(); _ = Task.Delay(20).ContinueWith(_ => frame.Continue = false, TaskScheduler.Default); Dispatcher.PushFrame(frame); }
        }
        private static IEnumerable<FrameworkElement> Parts(DependencyObject from) => LogicalTreeHelper.GetChildren(from).OfType<FrameworkElement>().Where(e => e.Visibility == Visibility.Visible).SelectMany(e => new[] { e }.Concat(Parts(e)));
        private static string T(string key, params object[] with) => string.Format(LocaleManager.Loc(key), with);
        private static string[] Read(Pc pc) => Parts((FrameworkElement)pc.Window.Content).OfType<TextBlock>().Select(t => t.Text).Where(t => t.Length > 0).ToArray();
        private static ButtonBase? Find(Pc pc, string text) => Parts((FrameworkElement)pc.Window.Content).OfType<ButtonBase>().FirstOrDefault(b => AutomationProperties.GetName(b) == text || b.Content is string s && s == text || b.Content is TextBlock t && t.Text == text);
        /// <summary>The way a screen reader does it, which never clicks.</summary>
        private static void Tick(Pc pc, string key) => ((System.Windows.Automation.Provider.IToggleProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(Find(pc, T(key))!).GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle)).Toggle();
        private static void Press(Pc pc, string key, params object[] with)
        {
            string text = T(key, with); var button = Find(pc, text) ?? throw new InvalidOperationException($"There's no \"{text}\". {pc.Says}\n{string.Join("\n", Read(pc))}"); Assert.True(button.IsEnabled, text);
            if (button is ToggleButton on) on.IsChecked = on.IsChecked != true; button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        private static void Type(Pc pc, string label, string text) => Parts((FrameworkElement)pc.Window.Content).OfType<TextBox>().Single(b => AutomationProperties.GetName(b) == T(label)).Text = text;
        private static void On(Pc pc, SyncPage page) { Until(() => pc.Desk.Page == page && !pc.Desk.IsBusy, () => pc.Says + ", and not " + page); Wait(); }
        private static void Wait() { var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => frame.Continue = false), DispatcherPriority.ApplicationIdle); Dispatcher.PushFrame(frame); }
        private static void Sees(Pc pc, string key, params object[] with) => Until(() => Read(pc).Contains(T(key, with)), () => $"It doesn't say \"{T(key, with)}\". {pc.Says}\n{string.Join("\n", Read(pc))}");

        // ---- every language ----

        private const BindingFlags Own = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        private readonly SortedSet<string> _tight = new(StringComparer.Ordinal);
        private static double Scale { get; } = int.TryParse(Environment.GetEnvironmentVariable("KILLENDAR_SYNC_SCALE"), out int percent) ? percent / 100.0 : 1.25;

        /// <summary>The page in each language, in 98SE too because its letters are others: each row of buttons is one row, and no word is cut. At 125%, or at KILLENDAR_SYNC_SCALE.</summary>
        private void Fits(Pc pc, string name)
        {
            // The two at the end of the way are the same again.
            if (name.StartsWith("two-", StringComparison.Ordinal)) return;
            Everywhere(name, () =>
            {
                // Closed at once, or each change of language draws every one of them again. The desk is still the other window's.
                var window = pc.Another(); var all = (FrameworkElement)window.Content; window.Content = null;
                all.UseLayoutRounding = window.UseLayoutRounding; TextOptions.SetTextFormattingMode(all, TextOptions.GetTextFormattingMode(window)); TextBlock.SetFontFamily(all, window.FontFamily); foreach (string over in new[] { "_ended", "_leaving" }) typeof(SyncDialog).GetField(over, Own)!.SetValue(window, true); window.Close();
                foreach (var box in Parts(all).OfType<CheckBox>().ToArray()) box.IsChecked = true; return all;
            }, 452);
        }

        /// <summary>The sentences that have a button beside them, most of which nobody here gets to see, and the page that's gone too soon.</summary>
        private void Lines(Pc pc)
        {
            var pairs = new (string Button, string[] Sentences)[]
            {
                ("Str_Sync_EnterCode", ["Copy", "NotThisDevice", "RemovedBy", "Removed", "Forked", "Twin"]), ("Str_Sync_ActAgain", ["KeysClosed"]), ("Str_Btn_Update", ["Newer", "NewerOn"]), ("Str_Sync_ActPutBack", ["Gone"]),
                ("Str_Sync_ActDecide", ["Joining", "Backup", "Vanished", "VanishedBy", "Offer"]), ("Str_Sync_ActKeep", ["CopyEnds"]), ("Str_Sync_ActStop", ["CodeWaits"]), ("Str_Sync_ActShow", ["CodeNotSaved"]), ("Str_Sync_NewCode", ["CodeMissing"]), ("Str_Btn_OK", ["LeftOut", "Wrong"]),
            };
            // These never come first, and only the first sentence has the larger letters.
            string[] later = ["Offer", "CopyEnds", "CodeWaits", "CodeNotSaved", "CodeMissing", "LeftOut"];
            object Made(string name, params object?[] with) => typeof(SyncDialog).GetMethods(Own).Single(m => m.Name == name && m.GetParameters() is var p && p.Length == with.Length && (name != "Push" || p[1].ParameterType == typeof(Action))).Invoke(null, with);
            Everywhere("lines", () =>
            {
                var all = new StackPanel();
                foreach (var (button, sentences) in pairs) foreach (string key in sentences)
                    all.Children.Add((Grid)Made("Row", Made("Words", string.Format(LocaleManager.Loc("Str_Sync_" + key), "Laptop", "Work", "Laptop"), later.Contains(key) ? 12.0 : 14.0, "TextBrush", 0.0), Made("Push", T(button), new Action(() => { }), false, false), SyncTone.Asks, 0.0, true));
                return all;
            }, 376);
            var page = typeof(SyncDesk).GetProperty("Page")!; var was = pc.Desk.Page; page.SetValue(pc.Desk, SyncPage.Adding);
            try { Fits(pc, "adding"); } finally { page.SetValue(pc.Desk, was); }
        }

        private void Everywhere(string name, Func<FrameworkElement> make, double wide)
        {
            var spoke = LocaleManager.Current;
            foreach (var theme in new[] { Theme.SE98, Theme.Dark })
            {
                ThemeManager.Apply(theme);
                foreach (Locale language in Enum.GetValues(typeof(Locale)))
                {
                    LocaleManager.Apply(language);
                    var all = make();
                    VisualTreeHelper.SetRootDpi(all, new DpiScale(Scale, Scale)); all.Measure(new Size(wide, double.PositiveInfinity)); all.Arrange(new Rect(0, 0, wide, all.DesiredSize.Height)); all.UpdateLayout();
                    foreach (string what in Tight(all)) _tight.Add($"{name}, {language}, {theme}, {what}");
                }
            }
            LocaleManager.Apply(spoke);
        }

        private static IEnumerable<string> Tight(FrameworkElement all)
        {
            foreach (var part in Seen(all).ToArray())
            {
                if (part is WrapPanel row)
                {
                    var buttons = row.Children.OfType<FrameworkElement>().Where(b => b.Visibility == Visibility.Visible).ToArray();
                    if (buttons.Select(b => Math.Round(b.TranslatePoint(default, row).Y)).Distinct().Count() > 1) yield return "more than one row: " + string.Join(", ", buttons.Select(AutomationProperties.GetName));
                }
                if (part is ButtonBase && LayoutInformation.GetLayoutClip(part)?.Bounds is { } left && (part.RenderSize.Width - left.Width > 1 || part.RenderSize.Height - left.Height > 1)) yield return $"a button is cut: {AutomationProperties.GetName(part)}, {left.Size} of {part.RenderSize}";
                if (part is not TextBlock text || text is Glyph || string.IsNullOrEmpty(text.Text)) continue;
                double Wide(string words)
                {
                    var alone = new TextBlock { Text = words, FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight, FontStyle = text.FontStyle, Language = text.Language, FlowDirection = text.FlowDirection, UseLayoutRounding = true };
                    TextOptions.SetTextFormattingMode(alone, TextOptions.GetTextFormattingMode(text)); VisualTreeHelper.SetRootDpi(alone, new DpiScale(Scale, Scale)); alone.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); return alone.DesiredSize.Width;
                }
                // Chinese and Japanese go on in the next line after any letter.
                bool anywhere = LocaleManager.LanguageTag is "ja-JP" or "zh-CN" or "zh-TW";
                foreach (string word in text.TextWrapping == TextWrapping.NoWrap ? [text.Text] : anywhere ? [] : text.Text.Split(' ', '\n', '-', '/', '\u200B'))
                    // No letter is wider than twice its height, so a short word needs no measuring, which takes the most time here.
                    if (word.Length * text.FontSize * 2 > text.ActualWidth && Wide(word) > text.ActualWidth + 1) yield return $"cut: \"{word}\" is {Wide(word):0} wide and has {text.ActualWidth:0}";
            }
        }

        private static IEnumerable<FrameworkElement> Seen(DependencyObject from)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
                if (VisualTreeHelper.GetChild(from, i) is FrameworkElement { Visibility: Visibility.Visible } part) { yield return part; foreach (var more in Seen(part)) yield return more; }
        }

        private void Draw(Pc pc, string name)
        {
            Fits(pc, name);
            if (_shots == "") return;
            Wait(); var all = (FrameworkElement)pc.Window.Content; all.Opacity = 1;
            foreach (var theme in name.StartsWith("setup-3", StringComparison.Ordinal) || name.StartsWith("setup-6", StringComparison.Ordinal) ? new[] { Theme.Dark, Theme.Light, Theme.SE98 } : new[] { Theme.Dark })
            {
                ThemeManager.Apply(theme); Wait(); const double scale = 1.5; var ground = new Border { Child = null, Background = (Brush)Application.Current.FindResource("SurfaceBrush") };
                VisualTreeHelper.SetRootDpi(all, new DpiScale(scale, scale)); all.Measure(new Size(452, double.PositiveInfinity)); all.Arrange(new Rect(0, 0, 452, all.DesiredSize.Height)); all.UpdateLayout(); Wait();
                var size = new Size(452, all.DesiredSize.Height); ground.Measure(size); ground.Arrange(new Rect(size)); var bitmap = new RenderTargetBitmap((int)(size.Width * scale), (int)(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); bitmap.Render(ground); bitmap.Render(all);
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using var file = File.Create(Path.Combine(_shots, name + (theme == Theme.Dark ? "" : "-" + theme) + ".png")); png.Save(file);
            }
            ThemeManager.Apply(Theme.Dark);
        }

        // ---- what somebody does ----

        /// <summary>The second one comes in with the code that the first one shows.</summary>
        private void Pair(Pc pc, Pc laptop, string shots)
        {
            On(pc, SyncPage.Invite); string code = pc.Desk.Invitation!.Code.ToString(); Assert.Contains(code, Read(pc)); Draw(pc, shots + "-3-invite");
            var icon = Assert.Single(Parts((FrameworkElement)pc.Window.Content).OfType<AppIcon>(), i => i.Width == 53); Assert.NotNull(icon.Source);
            FrameworkElement card = icon; while (card is not Canvas) card = (FrameworkElement)card.Parent;
            var strokes = Assert.Single(((Canvas)card).Children.OfType<System.Windows.Shapes.Path>(), p => p.Data.Bounds.Left < 0); Assert.Same(Application.Current.FindResource("AccentFillBrush"), strokes.Fill);
            Press(laptop, "Str_Sync_EnterCode"); On(laptop, SyncPage.Enter); Type(laptop, "Str_Sync_CodeLabel", code); Draw(laptop, shots + "-4-enter"); Press(laptop, "Str_Sync_Next"); On(laptop, SyncPage.Card);
            Sees(laptop, "Str_Sync_CardHead", "Steve-PC"); Sees(laptop, "Str_Sync_CardItems", "Work", pc.Store.Events.Count); Draw(laptop, shots + "-5-card"); Press(laptop, "Str_Sync_Join"); On(laptop, SyncPage.Asking); Draw(laptop, shots + "-5b-asking");
            On(pc, SyncPage.Guest); Sees(pc, "Str_Sync_GuestHead", "Laptop"); Draw(pc, shots + "-5c-guest"); Press(pc, "Str_Btn_Add");
        }

        private void Setup()
        {
            var pc = Add("Steve-PC", "one", "two"); var laptop = Add("Laptop"); On(pc, SyncPage.Off); Draw(pc, "setup-1-off");
            Type(pc, "Str_Sync_DeviceName", " "); Press(pc, "Str_Sync_TurnOn"); Sees(pc, "Str_Sync_NeedsName"); On(pc, SyncPage.Off); Draw(pc, "setup-2-no-name"); Type(pc, "Str_Sync_DeviceName", "Steve-PC");
            laptop.Bare = () => { laptop.Bare = null; laptop.Opened = "password"; };
            Press(pc, "Str_Sync_TurnOn"); Assert.False(((FrameworkElement)Find(pc, T("Str_Sync_TurnOn"))!).IsEnabled, "only once"); Pair(pc, laptop, "setup"); On(pc, SyncPage.Code); Sees(pc, "Str_Sync_Added", "Laptop");
            string code = pc.Desk.Code!.ToString(); Assert.Contains(code, Read(pc)); Draw(pc, "setup-6-code"); Press(pc, "Str_Sync_NotNow"); On(pc, SyncPage.Status); Sees(pc, "Str_Sync_CodeNotSaved"); On(laptop, SyncPage.Status);
            Until(() => laptop.Titles == "one two", () => laptop.Says); Press(pc, "Str_Sync_ActShow"); On(pc, SyncPage.Code); Assert.Contains(code, Read(pc)); Press(pc, "Str_Sync_CodeSaved"); On(pc, SyncPage.Status); Sees(pc, "Str_Sync_UpToDate"); Assert.DoesNotContain(T("Str_Sync_CodeNotSaved"), Read(pc));
            Sees(pc, "Str_Sync_ThisDevice"); Assert.Contains("Laptop", Read(pc)); Draw(pc, "setup-7-status"); laptop.Write("three"); Until(() => pc.Titles == "one three two", () => pc.Says);

            // Another code while the window is open, and then it isn't wanted.
            Press(pc, "Str_Sync_AddDevice"); On(pc, SyncPage.Invite); Assert.NotNull(pc.Desk.Invitation); Press(pc, "Str_Sync_Back"); On(pc, SyncPage.Status);
            Press(pc, "Str_Sync_NewCode"); On(pc, SyncPage.NewCode); Draw(pc, "setup-8-new-code"); Type(pc, "Str_Sync_HaveCode", "nonsense"); Press(pc, "Str_Sync_Next"); Sees(pc, "Str_Sync_NotACode"); Type(pc, "Str_Sync_HaveCode", code); Press(pc, "Str_Sync_Next"); On(pc, SyncPage.Code);
            Sees(pc, "Str_Sync_CodeNew"); Assert.DoesNotContain(code, Read(pc)); Press(pc, "Str_Sync_CodeSaved"); On(pc, SyncPage.Status); Sees(pc, "Str_Sync_NewCodeCounts");
            Press(pc, "Str_Sync_TurnOff"); On(pc, SyncPage.TurnOff); Assert.Null(Find(pc, T("Str_Sync_HaveCode"))); Tick(pc, "Str_Sync_EndCopy"); Sees(pc, "Str_Sync_EndCopyText"); Draw(pc, "setup-9-turn-off"); Press(pc, "Str_Sync_Back"); On(pc, SyncPage.Status);

            Press(pc, "Str_Sync_RemoveDevice"); if (pc.Desk.Page != SyncPage.Remove) ((ButtonBase)Find(pc, T("Str_Sync_RemoveDevice") + ", Laptop")!).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            On(pc, SyncPage.Remove); Sees(pc, "Str_Sync_RemoveHead", "Laptop"); Draw(pc, "setup-9b-remove"); Press(pc, "Str_Sync_LockOut"); On(pc, SyncPage.Status); Until(() => pc.Desk.Status!.Devices.Count == 1, () => pc.Says);
            Until(() => laptop.Sync.Host.Say().Headline.Key == "Str_Sync_RemovedBy", () => laptop.Says); Wait(); Draw(laptop, "setup-9c-removed"); Press(laptop, "Str_Sync_TurnOff"); On(laptop, SyncPage.TurnOff); Press(laptop, "Str_Sync_TurnOff"); On(laptop, SyncPage.Off); Assert.Equal("one three two", laptop.Titles);

            // Leaving the window, and what belongs to the app.
            Press(pc, "Str_Sync_Backups"); Assert.True(pc.IsClosed); Assert.Equal("backups", pc.Opened); pc.Sit(); Press(pc, "Str_Sys_Close"); Assert.True(pc.IsClosed); pc.Sit(); pc.Store.Close(); Until(() => pc.IsClosed, () => "a closed calendar has no sync window");
        }

        private void Both()
        {
            var pc = Add("Steve-PC", "one", "two"); var laptop = Add("Laptop", "mine"); laptop.Bare = () => { laptop.Bare = null; laptop.Opened = "password"; };
            Press(pc, "Str_Sync_TurnOn"); On(pc, SyncPage.Invite); string code = pc.Desk.LinkOf(pc.Desk.Invitation!.Code); Press(laptop, "Str_Sync_EnterCode"); Type(laptop, "Str_Sync_CodeLabel", code); Press(laptop, "Str_Sync_Next"); On(laptop, SyncPage.Card);
            Draw(laptop, "both-1-card"); Press(laptop, "Str_Btn_Encrypt"); Assert.Equal("password", laptop.Opened); Assert.Null(Find(laptop, T("Str_Btn_Encrypt"))); Press(laptop, "Str_Sync_Join"); On(pc, SyncPage.Guest); Press(pc, "Str_Btn_Add"); On(pc, SyncPage.Code); Press(pc, "Str_Sync_CodeSaved");
            On(laptop, SyncPage.Decide); Sees(laptop, "Str_Sync_OnlyHere", 1); Sees(laptop, "Str_Sync_OnlyThere", 2); Draw(laptop, "both-2-join"); Press(laptop, "Str_Sync_Back"); On(laptop, SyncPage.Status); Sees(laptop, "Str_Sync_Joining"); Draw(laptop, "both-3-later");
            Press(laptop, "Str_Sync_ActDecide"); On(laptop, SyncPage.Decide); Press(laptop, "Str_Sync_JoinThem"); On(laptop, SyncPage.Status); Until(() => laptop.Titles == "mine one two" && pc.Titles == "mine one two", () => laptop.Says + " | " + pc.Says);
        }

        private (Pc Pc, Pc Laptop) Two(params string[] titles)
        {
            var pc = Add("Steve-PC", titles); var laptop = Add("Laptop"); Press(pc, "Str_Sync_TurnOn"); Pair(pc, laptop, "two"); On(pc, SyncPage.Code); Press(pc, "Str_Sync_CodeSaved"); On(pc, SyncPage.Status); On(laptop, SyncPage.Status); Until(() => laptop.Titles == pc.Titles, () => laptop.Says); return (pc, laptop);
        }

        /// <summary>Both have Work. The PC turns sync on for Band too, and the laptop is asked without a code.</summary>
        private void Second()
        {
            // The PC has to hear the laptop's keys for later first, and nothing on the page says when it has.
            var (pc, laptop) = Two("milk"); var time = Stopwatch.StartNew(); Until(() => time.Elapsed.TotalSeconds > 4, () => ""); pc.Turn("Band"); Until(() => pc.Sync.Host.IsOff && Find(pc, T("Str_Sync_TurnOn")) != null, () => pc.Says); pc.Write("gig"); Press(pc, "Str_Sync_TurnOn"); On(pc, SyncPage.Invite); Sees(pc, "Str_Sync_Known"); Sees(pc, "Str_Sync_KnownFrom", "Work"); Draw(pc, "second-1-invite");
            ((ButtonBase)Find(pc, T("Str_Btn_Add") + ", Laptop, Work")!).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); On(pc, SyncPage.Code); Sees(pc, "Str_Sync_Offered", "Laptop", "Work"); Press(pc, "Str_Sync_CodeSaved"); On(pc, SyncPage.Status); Sees(pc, "Str_Sync_AskedSoon", "Work"); Draw(pc, "second-2-asked");
            pc.Turn("Work"); Sees(laptop, "Str_Sync_Offer", "Steve-PC", "Band"); Assert.Equal("milk", laptop.Titles); Draw(laptop, "second-3-offer"); Press(laptop, "Str_Sync_ActDecide"); On(laptop, SyncPage.Offered); Sees(laptop, "Str_Sync_OfferHead", "Band"); Sees(laptop, "Str_Sync_OfferFrom", "Steve-PC", 1); Draw(laptop, "second-4-offered");
            Press(laptop, "Str_Sync_NotNow"); On(laptop, SyncPage.Status); Sees(laptop, "Str_Sync_Offer", "Steve-PC", "Band"); Press(laptop, "Str_Sync_ActDecide"); On(laptop, SyncPage.Offered); laptop.Bare = () => laptop.Bare = null; Press(laptop, "Str_Btn_Add"); On(laptop, SyncPage.Status);
            Until(() => laptop.Titles == "gig", () => laptop.Says); Assert.Equal("Band", laptop.Desk.Title); Sees(laptop, "Str_Sync_NoPassword"); Draw(laptop, "second-5-yes"); Press(laptop, "Str_Btn_Encrypt"); Assert.DoesNotContain(T("Str_Sync_NoPassword"), Read(laptop));
            Until(() => _servers.Values.All(s => s.Devices == 2), () => "both let both in"); ((ButtonBase)Find(pc, T("Str_Sync_RemoveDevice") + ", Laptop")!).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); On(pc, SyncPage.Remove); Sees(pc, "Str_Sync_RemoveAlso", "Band"); Draw(pc, "second-6-remove");
            Press(pc, "Str_Sync_LockOut"); On(pc, SyncPage.Status); Until(() => _servers.Values.All(s => s.Devices == 1), () => "it's out of both");
        }

        /// <summary>No key ring on either of them, a new recovery code whose answer is lost, and keys that can't be opened anymore.</summary>
        private void Keys()
        {
            var pc = Add("Steve-PC", "milk"); var laptop = Add("Laptop"); Press(pc, "Str_Sync_TurnOn"); On(pc, SyncPage.Invite); Sees(pc, "Str_Sync_OnlyRights"); Draw(pc, "keys-1-invite"); Pair(pc, laptop, "two"); On(pc, SyncPage.Code); Press(pc, "Str_Sync_CodeSaved"); On(pc, SyncPage.Status);
            Sees(pc, "Str_Sync_OnlyRights"); On(laptop, SyncPage.Status); Sees(laptop, "Str_Sync_OnlyRights"); Until(() => laptop.Titles == "milk", () => laptop.Says); Draw(laptop, "keys-2-status");

            Press(pc, "Str_Sync_NewCode"); On(pc, SyncPage.NewCode); Press(pc, "Str_Sync_Next"); On(pc, SyncPage.Code); Sees(pc, "Str_Sync_CodeNew"); _servers.Values.Single().Unreachable = true; Press(pc, "Str_Sync_CodeSaved"); Sees(pc, "Str_Sync_CodeMayCount");
            Assert.DoesNotContain(T("Str_Sync_CodeNew"), Read(pc)); Assert.Equal(SyncPage.Code, pc.Desk.Page); Draw(pc, "keys-3-may-count"); _servers.Values.Single().Unreachable = false; Press(pc, "Str_Sync_CodeSaved"); On(pc, SyncPage.Status);

            laptop.Store.Close(); Until(() => laptop.IsClosed && laptop.Sync.Host.Ended.IsCompleted, () => "closed"); foreach (string file in Directory.GetFiles(laptop.Vault)) File.WriteAllBytes(file, [9, 9, 9]); laptop.Store.Open(laptop.File, null); laptop.Sit();
            Sees(laptop, "Str_Sync_KeysClosed"); Sees(laptop, "Str_Sync_KeysGone"); Assert.NotNull(Find(laptop, T("Str_Sync_ActAgain"))); Assert.Null(Find(laptop, T("Str_Sync_TurnOn"))); Draw(laptop, "keys-4-closed");
            Press(pc, "Str_Sync_AddDevice"); On(pc, SyncPage.Invite); Assert.DoesNotContain(T("Str_Sync_OnlyRights"), Read(pc)); Until(() => pc.Desk.Invitation != null, () => pc.Says); string code = pc.Desk.LinkOf(pc.Desk.Invitation!.Code);
            Press(laptop, "Str_Sync_EnterCode"); On(laptop, SyncPage.Enter); Type(laptop, "Str_Sync_CodeLabel", code); Press(laptop, "Str_Sync_Next"); On(laptop, SyncPage.Card); Press(laptop, "Str_Sync_Join"); On(pc, SyncPage.Guest); Press(pc, "Str_Btn_Add"); On(pc, SyncPage.Status);
            On(laptop, SyncPage.Decide); Press(laptop, "Str_Sync_JoinThem"); On(laptop, SyncPage.Status); laptop.Write("bread"); Until(() => pc.Titles == "bread milk", () => laptop.Says + " | " + pc.Says); Assert.Equal(3, pc.Desk.Status!.Devices.Count);
        }

        private void Backup()
        {
            var (pc, laptop) = Two("one", "two"); Sees(pc, "Str_Sync_UpToDate"); pc.Store.Close(); Until(() => pc.IsClosed, () => "closed"); string old = pc.File + ".old"; File.Copy(pc.File, old); pc.Store.Open(pc.File, null); pc.Sit(); pc.Write("three"); Until(() => laptop.Titles == "one three two", () => laptop.Says + " | " + pc.Says);
            Sees(pc, "Str_Sync_UpToDate"); pc.Store.Close(); Until(() => pc.Sync.Host.Ended.IsCompleted, () => "ended"); foreach (string beside in new[] { "-wal", "-shm" }) File.Delete(pc.File + beside); File.Copy(old, pc.File, true); pc.Store.Open(pc.File, null); pc.Sit(); Sees(pc, "Str_Sync_Backup");
            Lines(pc); Press(pc, "Str_Sync_ActDecide"); On(pc, SyncPage.Decide); Sees(pc, "Str_Sync_OnlyThere", 1); Draw(pc, "backup-1"); Press(pc, "Str_Sync_WhatsInSync"); On(pc, SyncPage.Status); Until(() => pc.Titles == "one three two", () => pc.Says);
        }

        private void Deleted()
        {
            var (pc, laptop) = Two(Enumerable.Range(10, 30).Select(i => "a" + i).ToArray()); foreach (var e in pc.Store.Events.Take(25).ToArray()) pc.Store.Delete(e.Id);
            Until(() => laptop.Desk.Status?.Vanished != null, () => laptop.Says); Wait(); Draw(laptop, "deleted-1-status"); Press(laptop, "Str_Sync_ActDecide"); On(laptop, SyncPage.Vanished); Sees(laptop, "Str_Sync_VanishedBy", 25, 30, "Steve-PC"); Draw(laptop, "deleted-2"); Press(laptop, "Str_Sync_BringBack"); On(laptop, SyncPage.Status);
            Until(() => pc.Store.Events.Count() == 30 && laptop.Store.Events.Count() == 30, () => pc.Says + " | " + laptop.Says);
        }
    }
}

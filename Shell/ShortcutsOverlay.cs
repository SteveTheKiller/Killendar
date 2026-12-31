using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;   // the keycap hover lift
using System.Windows.Shapes;            // the accent bar under each bound key
using Killendar.Services;

// ============================================================
// The keyboard shortcuts overlay: F1, with a LIST view and a MAP view the user toggles between.
//
// ONE binding table drives both views and nothing else restates it. KillerPDF - where this
// pattern comes from - keeps its table twice, once in ShortcutsOverlay.cs for the list and again
// in KeyboardMapOverlay.cs for the map, and the two can drift. Killendar has ~20 bindings, so a
// single table is easy and the drift is designed out instead of managed.
//
// This is a MainWindow partial in Shell/ rather than a Features/ controller on purpose: it reads
// no store, owns no state worth testing headlessly, and every method here needs the window's own
// named elements. It sits beside Shortcuts.cs, which owns the key handling it documents.
// ============================================================
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        /// <summary>What a binding belongs to. Drives the color of the bar under a key on the
        /// map and the group it lands in on the list. Same five the website map uses.</summary>
        private enum KsCat { View, Nav, Appt, File, Help }
        private enum KsLayer { Base, Ctrl, Alt, CtrlShift, AltShift }

        /// <summary>
        /// One binding. <paramref name="Caps"/> are the map key ids it should light (the ids in
        /// KbRows), so a single action can own several keys - M and 1 are both Month view.
        /// LabelKey is a Str_* resource key so the overlay follows the active locale.
        /// </summary>
        private readonly struct KsBinding(string keys, string labelKey, MainWindow.KsCat cat, bool ctrl, params string[] caps)
        {
            public readonly string Keys = keys;        // how it reads on the list, e.g. "M or 1"
            public readonly string LabelKey = labelKey;    // Str_* resource key
            public readonly KsCat Cat = cat;
            public KsLayer Layer => Keys.StartsWith("Ctrl+Shift+") ? KsLayer.CtrlShift
                : Keys.StartsWith("Alt+Shift+") ? KsLayer.AltShift
                : Keys.StartsWith("Alt+") ? KsLayer.Alt : ctrl ? KsLayer.Ctrl : KsLayer.Base;
            public readonly string[] Caps = caps;      // map key ids to light
        }

        // ---- THE table. Mirrors Shell/Shortcuts.cs exactly; if a key changes there, change it
        //      here, and in killendar-landing/technical.html which hard-codes the same set. ----
        private static readonly KsBinding[] KsAll =
        [
            new("M or 1",   "Str_KS_Month",    KsCat.View, false, "M", "D1"),
            new("W or 2",   "Str_KS_Week",     KsCat.View, false, "W", "D2"),
            new("D or 3",   "Str_KS_Day",      KsCat.View, false, "D", "D3"),
            new("A or 4",   "Str_KS_Agenda",   KsCat.View, false, "A", "D4"),
            new("Y or 5",   "Str_KS_Year",     KsCat.View, false, "Y", "D5"),
            new("R",        "Str_KS_MonthMode", KsCat.View, false, "R"),
            new("Ctrl+Shift+Plus / Minus / 0", "Str_KS_AppSize", KsCat.View, true, "Equals", "Minus", "D0"),
            new(RailSizes.Keys, "Str_KS_RailSize", KsCat.View, false, "Equals", "Minus", "D0"),
            new("Alt+Shift+G", "Str_Theme_FilmGrain", KsCat.View, false, "G"),
            new("Alt+Shift+Left / Right", "Str_KS_SidebarSide", KsCat.View, false, "Left", "Right"),
            // Mouse gestures from Controls/AltDrag.cs, not Shortcuts.cs. No caps: no single key to light.
            new("Alt+drag", "Str_KS_AltMove", KsCat.View, false),
            new("Alt+right-drag", "Str_KS_AltResize", KsCat.View, false),

            new("Ctrl+F",   "Str_KS_Search",   KsCat.Nav,  true,  "F"),
            new("Ctrl+G",   "Str_KS_GoToDate", KsCat.Nav,  true,  "G"),
            new("Left / ,", "Str_KS_Prev",     KsCat.Nav,  false, "Left", "Comma"),
            new("Right / .","Str_KS_Next",     KsCat.Nav,  false, "Right", "Period"),
            // A mouse gesture from Views/PanHand.cs, so no caps, like Alt+drag.
            new("Space+drag", "Str_KS_Hand", KsCat.Nav, false),
            new("T",        "Str_KS_Today",    KsCat.Nav,  false, "T"),
            new("Alt+Left / Right", "Str_KS_History", KsCat.Nav, false, "Left", "Right"),

            new("N",        "Str_KS_New",      KsCat.Appt, false, "N"),
            new("Q",        "Str_KS_QuickAdd", KsCat.Appt, false, "Q"),
            new("O",        "Str_KS_FreeTime", KsCat.Nav,  false, "O"),
            new("F9",       "Str_KS_Panel",    KsCat.Appt, false, "F9"),
            new("Ctrl+N",   "Str_KS_New",      KsCat.Appt, true,  "N"),
            new("Ctrl+Enter", "Str_KS_SaveAppt", KsCat.Appt, true, "Enter"),
            new("Ctrl+Delete", "Str_KS_DeleteAppt", KsCat.Appt, true, "Del"),
            new("Alt+A",    "Str_KS_AllDay",   KsCat.Appt, false, "A"),
            new("Alt+R",    "Str_KS_Repeats",  KsCat.Appt, false, "R"),
            new("Ctrl+Shift+M", "Str_KS_ShrinkAppt", KsCat.Appt, true, "M"),
            new("Ctrl+D",   "Str_KS_Duplicate", KsCat.Appt, true, "D"),
            new("Alt+Arrows", "Str_KS_Nudge",  KsCat.Appt, false, "Up", "Down", "Left", "Right"),
            new("Ctrl+Z",   "Str_KS_Undo",     KsCat.Appt, true,  "Z"),
            new("Ctrl+Y",   "Str_KS_Redo",     KsCat.Appt, true,  "Y"),

            new("Ctrl+I",   "Str_KS_Import",   KsCat.File, true,  "I"),
            new("Ctrl+E",   "Str_KS_Export",   KsCat.File, true,  "E"),
            new("F5",       "Str_KS_Reload",   KsCat.File, false, "F5"),
            new("Ctrl+L",   "Str_KS_Lock",     KsCat.File, true,  "L"),

            new("F1",       "Str_KS_ThisList", KsCat.Help, false, "F1"),
            new("F12",      "Str_KS_About",    KsCat.Help, false, "F12"),
            // App Settings (AppSettings.cs), the family settings key. Plain Ctrl, so it never
            // collides with the bare comma that steps back a month, week or day.
            new("Ctrl+,",   "Str_Settings_Title", KsCat.Help, true, "Comma"),
            new("Esc",      "Str_KS_Close",    KsCat.Help, false, "Esc"),
        ];

        // Category colors are the KsCat* THEME BRUSHES in Themes/*.xaml - "KsCat" + the enum name.
        // They are not listed here any more: a hardcoded table cannot be retuned per theme, and the
        // neon set that is right on Dark is close to invisible on Light. Same mechanism, same
        // values and same per-theme retune as KillerPDF and KillerShell. (2026-07-30)

        private static readonly (KsCat Cat, string TitleKey)[] KsGroups =
        [
            (KsCat.View, "Str_KS_GrpViews"), (KsCat.Nav,  "Str_KS_GrpNav"),
            (KsCat.Appt, "Str_KS_GrpAppt"),  (KsCat.File, "Str_KS_GrpFile"),
            (KsCat.Help, "Str_KS_GrpHelp"),
        ];

        /// <summary>
        /// The keys bound to an action, written the way the overlay list writes them ("N / Ctrl+N"),
        /// or null when the action has none. Tooltips and menus read their keys from here, so they
        /// can never describe a key differently from the overlay.
        /// </summary>
        internal static string? ShortcutKeys(string labelKey)
        {
            var keys = KsAll.Where(b => b.LabelKey == labelKey).Select(b => b.Keys).ToArray();
            return keys.Length == 0 ? null : string.Join(" / ", keys);
        }

        /// <summary>The map keys a binding lights, found by how the list writes it ("Alt+Arrows"),
        /// or an empty list when no binding reads that way.</summary>
        internal static IReadOnlyList<string> ShortcutCaps(string keys)
            => KsAll.Where(b => b.Keys == keys).SelectMany(b => b.Caps).ToArray();

        /// <summary>A tooltip with the action's keys after it, as in "Import (Ctrl+I)".</summary>
        internal static string WithShortcut(string text, string labelKey)
            => KillerFamily.Layout.ShortcutHints.WithHint(text, ShortcutKeys(labelKey));

        private void RefreshNavigationTooltips()
        {
            bool rolling = PrevWeekBtn.Visibility == Visibility.Visible;
            PrevBtn.ToolTip = WithShortcut(Loc(rolling ? "Str_TT_PrevRange" : "Str_TT_Prev"), "Str_KS_Prev");
            NextBtn.ToolTip = WithShortcut(Loc(rolling ? "Str_TT_NextRange" : "Str_TT_Next"), "Str_KS_Next");
        }

        /// <summary>
        /// Every button that runs a bound action shows its keys (family rule: shortcuts appear on
        /// every action surface). The toolbar sets its own in ToolbarStyle.cs. Called at startup
        /// and after a language change, since these are set from code.
        /// </summary>
        private void ApplyShortcutTooltips()
        {
            RefreshNavigationTooltips();
            SidebarToggleBtn.ToolTip = PanelToggleTip();
            VersionLabel.ToolTip = WithShortcut(Loc("Str_TT_About"), "Str_KS_About");
            SettingsButton.ToolTip = WithShortcut(Loc("Str_Settings_Title"), "Str_Settings_Title");
            SaveAppointmentBtn.ToolTip = WithShortcut(Loc("Str_Btn_Save"), "Str_KS_SaveAppt");
            DeleteAppointmentBtn.ToolTip = WithShortcut(Loc("Str_Btn_Delete"), "Str_KS_DeleteAppt");
            AllDayToggle.ToolTip = WithShortcut(Loc("Str_KS_AllDay"), "Str_KS_AllDay");
            RepeatFreqButton.ToolTip = WithShortcut(Loc("Str_KS_Repeats"), "Str_KS_Repeats");
        }

        /// <summary>The panel button's tooltip for its current state, with B.</summary>
        private string PanelToggleTip()
            => WithShortcut(Loc(_sidebarOpen ? "Str_TT_PanelHide" : "Str_TT_PanelShow"), "Str_KS_Panel");

        // Arrow and hamburger key caps, built from codepoints rather than typed literally. This
        // file is BOM-less UTF-8 and must stay 0 non-ASCII bytes - the same rule About.cs and the
        // rail chevrons follow, for the same reason: a literal glyph does not survive tooling.
        // These MUST be declared before KbRows, because static field initializers run in
        // declaration order and KbRows reads them.
        private static readonly string CapLeft  = ((char)0x2190).ToString();   // left arrow
        private static readonly string CapUp    = ((char)0x2191).ToString();   // up arrow
        private static readonly string CapRight = ((char)0x2192).ToString();   // right arrow
        private static readonly string CapDown  = ((char)0x2193).ToString();   // down arrow
        private static readonly string CapBack  = ((char)0x232B).ToString();   // erase to the left
        private static readonly string CapMenu  = ((char)0x2630).ToString();   // trigram, the menu key

        // Keyboard rows for the map: (id, cap, width units). An empty id is a gap.
        private static readonly (string Id, string Cap, double W)[][] KbRows =
        [
            [("Esc","Esc",1), ("","",0.8), ("F1","F1",1), ("F2","F2",1), ("F3","F3",1), ("F4","F4",1), ("","",0.6),
             ("F5","F5",1), ("F6","F6",1), ("F7","F7",1), ("F8","F8",1), ("","",0.6),
             ("F9","F9",1), ("F10","F10",1), ("F11","F11",1), ("F12","F12",1)],
            [("Grave","`",1), ("D1","1",1), ("D2","2",1), ("D3","3",1), ("D4","4",1), ("D5","5",1), ("D6","6",1),
             ("D7","7",1), ("D8","8",1), ("D9","9",1), ("D0","0",1), ("Minus","-",1), ("Equals","=",1), ("Back",CapBack,2),
             ("","",0.6), ("Ins","Ins",1), ("Home","Home",1), ("PgUp","PgUp",1)],
            [("Tab","Tab",1.5), ("Q","Q",1), ("W","W",1), ("E","E",1), ("R","R",1), ("T","T",1), ("Y","Y",1),
             ("U","U",1), ("I","I",1), ("O","O",1), ("P","P",1), ("LBr","[",1), ("RBr","]",1), ("BSl","\\",1.5),
             ("","",0.6), ("Del","Del",1), ("End","End",1), ("PgDn","PgDn",1)],
            [("Caps","Caps",1.8), ("A","A",1), ("S","S",1), ("D","D",1), ("F","F",1), ("G","G",1), ("H","H",1),
             ("J","J",1), ("K","K",1), ("L","L",1), ("Semi",";",1), ("Quote","'",1), ("Enter","Enter",2.2)],
            [("Shift","Shift",2.3), ("Z","Z",1), ("X","X",1), ("C","C",1), ("V","V",1), ("B","B",1), ("N","N",1),
             ("M","M",1), ("Comma",",",1), ("Period",".",1), ("Slash","/",1), ("RShift","Shift",2.7),
             ("","",1.6), ("Up",CapUp,1)],
            [("Ctrl","Ctrl",1.5), ("Win","Win",1.2), ("Alt","Alt",1.5), ("Space","",6.8), ("RAlt","Alt",1.5),
             ("Menu",CapMenu,1), ("RCtrl","Ctrl",1.5), ("","",0.6),
             ("Left",CapLeft,1), ("Down",CapDown,1), ("Right",CapRight,1)],
        ];

        // 46, matching KillerPDF's U. Killendar was drawing at 42, so the same keyboard came out
        // ~9% smaller than the reference for no reason. (2026-07-30)
        private const double KbUnit = 46;
        private bool _ksMapView;

        // Loc() is NOT redeclared here: Shell/Language.cs already defines it on MainWindow, and a
        // second one with the same signature in another partial is CS0111.

        // ---- Show / hide ----

        private void ToggleShortcutsOverlay()
        {
            if (ShortcutsOverlay.Visibility == Visibility.Visible) { FadeOverlayOut(ShortcutsOverlay); return; }
            // Only one overlay at a time - About and this one would otherwise stack.
            if (AboutOverlay.Visibility == Visibility.Visible) AboutOverlay.Visibility = Visibility.Collapsed;
            ApplyShortcutView(read: true);
            FadeOverlayIn(ShortcutsOverlay);
        }

        private void ShortcutsButton_Click(object sender, RoutedEventArgs e) => ToggleShortcutsOverlay();
        private void ShortcutsOverlay_Click(object sender, MouseButtonEventArgs e) => FadeOverlayOut(ShortcutsOverlay);
        private void ShortcutsCard_Click(object sender, MouseButtonEventArgs e) => e.Handled = true;
        private void ShortcutsClose_Click(object sender, RoutedEventArgs e) => FadeOverlayOut(ShortcutsOverlay);

        private void KsViewList_Click(object sender, RoutedEventArgs e)     => ApplyShortcutView(false, persist: true);
        private void KsViewKeyboard_Click(object sender, RoutedEventArgs e) => ApplyShortcutView(true,  persist: true);

        /// <summary>Switches the overlay between the list and the map. The choice persists, so the
        /// one you prefer is the one that opens next time.</summary>
        private void ApplyShortcutView(bool keyboard = false, bool persist = false, bool read = false)
        {
            if (read) keyboard = Settings.Get("ShortcutsMapView") == "1";
            _ksMapView = keyboard;
            if (persist) Settings.Set("ShortcutsMapView", keyboard ? "1" : "0");

            // Toggle the ScrollViewer, not the StackPanel inside it: collapsing the inner panel
            // leaves the scroller in the tree still holding its MaxHeight.
            KsListHostScroll.Visibility = keyboard ? Visibility.Collapsed : Visibility.Visible;
            KsMapHost.Visibility        = keyboard ? Visibility.Visible   : Visibility.Collapsed;
            KsViewList.Tag     = keyboard ? null : "on";
            KsViewKeyboard.Tag = keyboard ? "on" : null;

            // The card is sized per VIEW, as KillerPDF does it (ApplyShortcutView: 1080 keyboard,
            // 640 list). A keyboard needs the room; a list of shortcut rows at 1080 is a wall of
            // whitespace with the keys on one edge and the descriptions on the other.
            ShortcutCardGrid.MaxWidth = keyboard ? 1080 : 640;

            if (keyboard) BuildKeyboardMap(); else BuildShortcutsList();
        }

        // ---- LIST view ----

        private void BuildShortcutsList()
        {
            KsListHost.Children.Clear();

            // The map needs one binding per physical key, but the readable list should not repeat
            // an action merely because it has a compatibility alias. In particular N and Ctrl+N
            // become one row here while remaining separate keys on the two map layers.
            var display = KsAll
                .GroupBy(x => (x.Cat, x.LabelKey))
                .ToDictionary(g => g.Key, g => (Keys: string.Join(" / ", g.Select(x => x.Keys)), Binding: g.First()));

            var columns = new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var left = new StackPanel();
            var right = new StackPanel();
            Grid.SetColumn(left, 0);
            Grid.SetColumn(right, 2);
            columns.Children.Add(left);
            columns.Children.Add(right);

            static TextBlock KeyText(string keys) => new()
            {
                Text = keys, FontSize = 11.5, Margin = new Thickness(0, 0, 10, 0), TextWrapping = TextWrapping.Wrap,
            };
            double keyWidth = KeyColumn.Width(KsListHost, KeyText(""), display.Values.Select(x => x.Keys), least: 104);

            for (int groupIndex = 0; groupIndex < KsGroups.Length; groupIndex++)
            {
                var (cat, titleKey) = KsGroups[groupIndex];
                // File belongs beneath navigation on the left; appointments and help balance it
                // on the right. Groups stay intact rather than splitting at an arbitrary row.
                var host = cat is KsCat.View or KsCat.Nav or KsCat.File ? left : right;
                var header = new TextBlock
                {
                    Text = Loc(titleKey),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, host.Children.Count == 0 ? 0 : 14, 0, 6),
                };
                // Theme brush, like the map - the LIST's section headings are the same category
                // colors, which is what ties the two views together.
                header.SetResourceReference(TextBlock.ForegroundProperty, "KsCat" + cat);
                host.Children.Add(header);

                foreach (var (shortcutKeys, binding) in display.Where(x => x.Key.Cat == cat).Select(x => x.Value))
                {
                    var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(keyWidth) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    var keys = KeyText(shortcutKeys);
                    keys.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
                    grid.Children.Add(keys);

                    var label = new TextBlock
                    {
                        Text = Loc(binding.LabelKey), FontSize = 11.5,
                        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0)
                    };
                    label.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                    Grid.SetColumn(label, 1);
                    grid.Children.Add(label);

                    host.Children.Add(grid);
                }
            }
            KsListHost.Children.Add(columns);
        }

        // ---- MAP view ----

        private void BuildKeyboardMap()
        {
            KsMapRows.Children.Clear();
            // Which cap ids are lit, and with what, on the layer being shown.
            var lit = new Dictionary<string, KsBinding>();
            foreach (var b in KsAll.Where(x => x.Layer == _ksLayer))
                foreach (var cap in b.Caps)
                    lit[cap] = b;

            foreach (var row in KbRows)
            {
                var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4) };
                foreach (var (id, cap, w) in row)
                {
                    if (id.Length == 0)
                    {
                        panel.Children.Add(new Border { Width = KbUnit * w });
                        continue;
                    }
                    panel.Children.Add(BuildKeyCap(cap, w, lit.TryGetValue(id, out var b) ? b : (KsBinding?)null));
                }
                KsMapRows.Children.Add(panel);
            }

            // The detail line under the board - KillerPDF's _kbDetail. The hovered key's shortcut
            // and full action, at a size you can actually read, so a caption that had to be
            // ellipsized on a narrow cap is still recoverable.
            _kbDetail = new TextBlock
            {
                Text = " ", FontSize = 12.5,
                Margin = new Thickness(2, 10, 0, 0), Height = 18,
            };
            _kbDetail.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
            KsMapRows.Children.Add(_kbDetail);

            KsLayerBase.Tag = _ksLayer == KsLayer.Base ? "on" : null;
            KsLayerCtrl.Tag = _ksLayer == KsLayer.Ctrl ? "on" : null;
            KsLayerAlt.Tag = _ksLayer == KsLayer.Alt ? "on" : null;
            KsLayerCtrlShift.Tag = _ksLayer == KsLayer.CtrlShift ? "on" : null;
            KsLayerAltShift.Tag = _ksLayer == KsLayer.AltShift ? "on" : null;
        }

        /// <summary>Reads out the hovered key. Rebuilt with the board, so it is re-created on every
        /// layer switch rather than held across one.</summary>
        private TextBlock? _kbDetail;

        private KsLayer _ksLayer;

        private void KsLayerBase_Click(object sender, RoutedEventArgs e) { _ksLayer = KsLayer.Base; BuildKeyboardMap(); }
        private void KsLayerCtrl_Click(object sender, RoutedEventArgs e) { _ksLayer = KsLayer.Ctrl; BuildKeyboardMap(); }
        private void KsLayerAlt_Click(object sender, RoutedEventArgs e) { _ksLayer = KsLayer.Alt; BuildKeyboardMap(); }
        private void KsLayerCtrlShift_Click(object sender, RoutedEventArgs e) { _ksLayer = KsLayer.CtrlShift; BuildKeyboardMap(); }
        private void KsLayerAltShift_Click(object sender, RoutedEventArgs e) { _ksLayer = KsLayer.AltShift; BuildKeyboardMap(); }

        /// <summary>
        /// One keycap, built to KillerPDF's geometry exactly - KeyboardMapOverlay.cs BuildKeyboardView
        /// is the source of truth for this map and Killendar had drifted from it:
        ///
        ///   * a Grid, not a StackPanel. The cap letter is pinned TOP and the action caption pinned
        ///     BOTTOM, so both sit at the same height on every key whatever the caption's length.
        ///     Stacked, they centered as a group and the letters wandered up and down the row.
        ///   * the action caption lives in a ClipToBounds Border so a long one can marquee on hover
        ///     instead of being silently ellipsized - that caption is the whole point of the map.
        ///   * hover lifts the cap 3px, the same lift the killertools.net cards use.
        ///
        /// The one deliberate difference is color: KillerPDF has a single Accent, Killendar tints
        /// each key by its category (the neon set shared with the website map).
        /// </summary>
        private Border BuildKeyCap(string cap, double w, KsBinding? bound)
        {
            var capText = new TextBlock
            {
                Text = cap, FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 0, 0),
            };
            capText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

            var act = new TextBlock
            {
                FontSize = 8.5, HorizontalAlignment = HorizontalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Visibility = Visibility.Collapsed,
                RenderTransform = new TranslateTransform(),
            };
            var actHost = new Border
            {
                ClipToBounds = true, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(2, 0, 2, 5), Child = act,
            };
            var bar = new Rectangle
            {
                Height = 3, VerticalAlignment = VerticalAlignment.Bottom, RadiusX = IsRetro ? 1.5 : 0, RadiusY = IsRetro ? 1.5 : 0,
                Margin = new Thickness(3, 0, 3, 0), Visibility = Visibility.Collapsed,
            };

            var inner = new Grid();
            inner.Children.Add(capText);
            inner.Children.Add(actHost);
            inner.Children.Add(bar);

            var key = new KeyCap
            {
                Width = KbUnit * w - 4, Height = 44, CornerRadius = new CornerRadius(IsRetro ? 4 : 0),
                BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 4, 0),
                Child = inner,
            };
            // KeyCapBrush, not SurfaceBrush directly: the cap tracks SurfaceBrush on every theme
            // that does not declare it, but 98SE paints its caps white so the map does not read as
            // a slab of button-face gray. Same key in KillerScan and KillerShell.
            key.SetResourceReference(Border.BackgroundProperty, "KeyCapBrush");

            if (bound is KsBinding b)
            {
                // THEME BRUSHES, via SetResourceReference - "KsCat" + the category name, exactly as
                // KillerPDF and KillerShell do it. These used to be hardcoded hex in KsColors,
                // which meant the neon set was painted on the Light theme too, where it is close to
                // invisible, and a live theme switch left the board on the old palette.
                // (2026-07-30)
                string catKey = "KsCat" + b.Cat;
                key.SetResourceReference(Border.BorderBrushProperty, catKey);
                act.Text = Loc(b.LabelKey);
                act.SetResourceReference(TextBlock.ForegroundProperty, catKey);
                act.Visibility = Visibility.Visible;
                bar.SetResourceReference(Shape.FillProperty, catKey);
                bar.Visibility = Visibility.Visible;

                // A bound key is a keyboard stop too: focus shows the same detail line as the pointer, and a screen
                // reader reads that line as the key's name.
                string spoken = b.Keys + "   " + Loc(b.LabelKey);
                key.Focusable = true;
#if NET48 || WINDOWS
                // Only a Control gets the family's focus ring by itself. The Linux window draws its own over any of them.
                key.FocusVisualStyle = KillerFamily.Accessibility.AccessibleControls.FocusStyleFor(key);
#endif
                System.Windows.Automation.AutomationProperties.SetName(key, spoken);
                key.GotKeyboardFocus += (_, _2) => _kbDetail?.Text = spoken;
                key.LostKeyboardFocus += (_, _2) => _kbDetail?.Text = " ";

                // Only a bound key lifts - dummies staying put is what makes the lit ones read as
                // the interactive set.
                var lift = new TranslateTransform();
                key.RenderTransform = lift;
                key.MouseEnter += (_, _2) =>
                {
                    _kbDetail?.Text = spoken;
                    lift.BeginAnimation(TranslateTransform.YProperty,
                        new DoubleAnimation(-3, Controls.Anim.Length(Controls.Anim.LiftMs)));
                };
                key.MouseLeave += (_, _2) =>
                {
                    _kbDetail?.Text = " ";
                    lift.BeginAnimation(TranslateTransform.YProperty,
                        new DoubleAnimation(0, Controls.Anim.Length(Controls.Anim.LowerMs)));
                };
            }
            else
            {
                key.SetResourceReference(Border.BorderBrushProperty, "CardBorderBrush");
                capText.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            }
            return key;
        }

        /// <summary>A keycap on the map. A plain Border has no automation peer, so a bound key would never reach a
        /// screen reader.</summary>
        private sealed class KeyCap : Border
        {
#if NET48 || WINDOWS
            protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
                new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this);
#else
            protected override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
                new Avalonia.Automation.Peers.ControlAutomationPeer(this);
#endif
        }
    }
}

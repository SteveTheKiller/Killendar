using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

// The Killendar - keyboard shortcuts. Partial of MainWindow.
//
// Single keys, no modifier. The one rule that makes that
// safe: a single-key shortcut must never fire while the user is typing, so everything bails out
// when focus is in a text field. Modified combinations (Ctrl+I, Ctrl+E) are checked first and are
// allowed regardless, since they cannot collide with typing.
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        private void UndoRedo(bool undo)
        {
            bool done = undo ? _store.Undo() : _store.Redo();
            if (done && _agendaDay != null) BuildDayAgendaRows();
            StatusText.Text = _store.LoadError != null
                ? string.Format(Loc("Str_Status_UndoFailed"), _store.LoadError)
                : Loc(done ? (undo ? "Str_Status_Undone" : "Str_Status_Redone")
                           : (undo ? "Str_Status_NothingToUndo" : "Str_Status_NothingToRedo"));
        }

        /// <summary>True when a text field has focus, so a bare letter belongs to the field.</summary>
        private static bool TypingInField()
            => Keyboard.FocusedElement is TextBox || Keyboard.FocusedElement is PasswordBox;

        /// <summary>The mouse's back and forward side buttons step through the views and dates
        /// visited, the same as Alt+Left and Alt+Right.</summary>
        private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.XButton1 && e.ChangedButton != MouseButton.XButton2) return;
            if (_security.IsLocked || !_store.IsOpen) return;
            if (e.ChangedButton == MouseButton.XButton1) _calendar.GoBack();
            else _calendar.GoForward();
            e.Handled = true;
        }

        /// <summary>Windows keeps Ctrl+Shift+0 for switching the input language and takes its
        /// key-down, so only the key-up arrives, and the app size resets on that.</summary>
        private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.D0 || _security.IsLocked || WhatsNewOwnsKey(e)) return;
            if (ShortcutKeyPolicy.AppSize(e.Key, Keyboard.Modifiers, _appScale) is not { } appSize) return;
            if (!_riding) ApplyAppScale(appSize, persist: true);
            e.Handled = true;
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Escape mid-drag only snaps the chip home, and no window shortcut sees that key.
            if (e.Key == Key.Escape && Views.DragCommit.TryCancel()) { e.Handled = true; return; }
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
            bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift;
            bool ctrlShortcut = ShortcutKeyPolicy.PlainCtrl(Keyboard.Modifiers);
            var shared = ShortcutKeyPolicy.Shared(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);

            // Ctrl+Q works while locked too, as Alt+F4 does. A draft is still asked about.
            if (shared == SharedKey.Quit)
            {
                e.Handled = true;
                if (!e.IsRepeat) Quit();
                return;
            }

            // Locked: no shortcut reaches the calendar; a key press asks for the password (Lock.cs).
            if (_security.IsLocked)
            {
                // After a canceled prompt Tab, Space and Enter reach the title-bar buttons, and the
                // window menu keys are never swallowed (LockedKeyPolicy).
                if (LockedKeyPolicy.Decide(true, _unlockDeclined, e.Key, e.SystemKey, Keyboard.Modifiers)
                    == LockedKeyAction.AskToUnlock)
                {
                    e.Handled = true;
                    AskToUnlock();
                }
                return;
            }

            // The What's new card is modal: Esc closes it and the app's shortcuts wait behind it.
            if (WhatsNewOwnsKey(e)) return;

            // Ctrl+Shift+Plus, Minus and 0 size the whole app, like the wheel over the title bar's
            // name. They work over a card and while typing, and wait out the sidebar's slide as the
            // wheel does (AppScale.Extras.cs).
            if (ShortcutKeyPolicy.AppSize(e.Key, Keyboard.Modifiers, _appScale) is { } appSize)
            {
                if (!_riding) ApplyAppScale(appSize, persist: true);
                e.Handled = true;
                return;
            }
            // Alt+Shift+Plus, Minus and 0 size the icon rail, under the same conditions (RailSizes.cs).
            if (!_riding && RailSizes.HandleKey(e)) return;
            // Shift+F12, beside About's F12, and over a card too: it opens the browser.
            if (shared == SharedKey.ReleaseNotes)
            {
                if (!e.IsRepeat) (_openReleaseNotes ?? _about.OpenReleaseNotes)();
                e.Handled = true;
                return;
            }

            if (AboutOverlay.Visibility == Visibility.Visible || ShortcutsOverlay.Visibility == Visibility.Visible)
            {
                if (e.Key == Key.Escape)
                {
                    if (AboutOverlay.Visibility == Visibility.Visible) AboutClose_Click(this, new RoutedEventArgs());
                    else FadeOverlayOut(ShortcutsOverlay);
                    e.Handled = true;
                    return;
                }
                if (!ctrl && !alt && !shift && e.Key == Key.F1)
                {
                    ToggleShortcutsOverlay();
                    e.Handled = true;
                    return;
                }
                if (!ctrl && !alt && !shift && e.Key == Key.F12)
                {
                    ShowAboutFromKey();
                    e.Handled = true;
                    return;
                }
                // Ctrl+, works over a card too, the way F12 does: the card steps aside first.
                if (ctrlShortcut && e.Key == Key.OemComma)
                {
                    ShowAppSettings();
                    e.Handled = true;
                    return;
                }
                // Let the focused overlay control handle its own input. Film grain is the
                // existing global action that remains safe while a modal card is visible.
                if (!(alt && shift && !ctrl && e.SystemKey == Key.G)) return;
            }

            if (HandleLocationSuggestionKey(e)) return;

            // Appointment-editor accelerators remain available while a text box owns focus.
            // Ctrl+Enter is used instead of Ctrl+S so a multiline description keeps its normal
            // editing behavior; destructive delete retains the editor's confirmation path.
            // Ctrl+D and Ctrl+Delete on a focused chip act on that chip's appointment through the
            // card's own paths, even when the editor holds a different one.
            if (ShortcutKeyPolicy.FocusedAppointment(Keyboard.FocusedElement) is { } chipEvent &&
                Views.CalendarChrome.AppointmentKeyAction(e.Key, Keyboard.Modifiers) is { } chipAction)
            {
                chipAction(chipEvent);
                e.Handled = true;
                return;
            }

            bool editingAppointment = _sidebarOpen && EditorScroll.Visibility == Visibility.Visible;
            if (editingAppointment && ctrlShortcut && e.Key == Key.Enter)
            {
                SaveAppointment_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }
            if (editingAppointment && ctrlShortcut && e.Key == Key.Delete &&
                DeleteAppointmentBtn.Visibility == Visibility.Visible)
            {
                DeleteAppointment_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }
            if (editingAppointment && ctrlShortcut && !shift && e.Key == Key.D && DuplicateAppointmentBtn.Visibility == Visibility.Visible)
            {
                _appointments.Duplicate();
                e.Handled = true;
                return;
            }
            // Alt+arrows move the appointment being edited: 15 minutes up or down, a day left or
            // right - the keyboard's way to do what dragging does.
            if (editingAppointment && alt && !shift && !ctrl &&
                e.SystemKey is Key.Up or Key.Down or Key.Left or Key.Right)
            {
                _appointments.Nudge(Services.MirroredKeys.Logical(e.SystemKey, FlowDirection) switch
                {
                    Key.Up => TimeSpan.FromMinutes(-15),
                    Key.Down => TimeSpan.FromMinutes(15),
                    Key.Left => TimeSpan.FromDays(-1),
                    _ => TimeSpan.FromDays(1),
                });
                e.Handled = true;
                return;
            }
            var editorAlt = editingAppointment
                ? ShortcutKeyPolicy.EditorAlt(e.SystemKey, Keyboard.Modifiers,
                    RepeatFreqButton.IsVisible && RepeatFreqButton.IsEnabled)
                : EditorAltAction.None;
            if (editorAlt == EditorAltAction.AllDay)
            {
                AllDayToggle.IsChecked = !AllDayToggle.IsChecked;
                AllDayToggle_Click(AllDayToggle, new RoutedEventArgs());
                e.Handled = true;
                return;
            }
            if (editorAlt == EditorAltAction.Repeat)
            {
                RepeatFreqButton_Click(RepeatFreqButton, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            // Alt+Shift+G, the family Film Grain chord. Safe while typing: a text field takes no
            // Alt chords.
            if (alt && shift && !ctrl && e.SystemKey == Key.G)
            {
                if (!e.IsRepeat) _themePicker.ToggleFilmGrain();   // Controls/ThemePicker.cs
                e.Handled = true;
                return;
            }

            // The other keys every Killer app shares, safe while typing for the same reason.
            if (shared is SharedKey.ThemeMenu or SharedKey.LanguageMenu or SharedKey.Sync or SharedKey.Lock)
            {
                e.Handled = true;
                if (e.IsRepeat) return;
                switch (shared)
                {
                    case SharedKey.ThemeMenu:    ThemeButton_Click(this, new RoutedEventArgs()); break;
                    case SharedKey.LanguageMenu: LangButton_Click(this, new RoutedEventArgs()); break;
                    case SharedKey.Sync:         SyncButton_Click(this, new RoutedEventArgs()); break;   // Syncing.cs
                    case SharedKey.Lock:         LockShortcut(); break;                                  // Lock.cs
                }
                return;
            }
            // Ctrl+Shift+Z is redo as well as Ctrl+Y, under the same conditions.
            if (shared == SharedKey.Redo && !TypingInField() && !editingAppointment)
            {
                UndoRedo(undo: false);
                e.Handled = true;
                return;
            }

            // Alt+Shift+Left or Right, the family keys for a movable pane: docks the appointment
            // panel to that side of the calendar, and the arrow of the side it is already on opens
            // or closes it. Safe while typing for the same reason. (SidebarDock.cs)
            if (alt && shift && !ctrl && (e.SystemKey == Key.Left || e.SystemKey == Key.Right))
            {
                // The arrow of the side you see: mirrored, the panel's right column shows on the left.
                bool right = Services.MirroredKeys.Logical(e.SystemKey, FlowDirection) == Key.Right;
                if (!e.IsRepeat)
                {
                    if (right == _sidebarRight) SidebarToggle_Click(this, new RoutedEventArgs());
                    else SelectSidebarSide(right);
                }
                e.Handled = true;
                return;
            }

            // Back and forward through the views and dates visited: Alt+Left and Alt+Right like a
            // browser, and the keyboard's own Back and Forward keys. While an appointment is open
            // Alt+arrows nudge it instead (above), so this only runs with the panel shut.
            if (!editingAppointment && !e.IsRepeat &&
                ((alt && !shift && !ctrl && (e.SystemKey == Key.Left || e.SystemKey == Key.Right)) ||
                 e.Key == Key.BrowserBack || e.Key == Key.BrowserForward))
            {
                if (e.SystemKey == Key.Left || e.Key == Key.BrowserBack) _calendar.GoBack();
                else _calendar.GoForward();
                e.Handled = true;
                return;
            }

            if (ctrl && shift && !alt && e.Key == Key.M &&
                _calendar.ToggleFocusedMonthAppointment())
            {
                e.Handled = true;
                return;
            }

            // ---- modified: safe while typing ----
            if (ctrlShortcut)
            {
                switch (e.Key)
                {
                    case Key.I: _ics.Import();          e.Handled = true; return;
                    case Key.E: _ics.Export();          e.Handled = true; return;
                    case Key.N: _calendar.NewAtAnchor(); e.Handled = true; return;
                    case Key.L: LockShortcut();          e.Handled = true; return;   // Lock.cs
                    case Key.F: OpenSearch();            e.Handled = true; return;   // Search.cs
                    case Key.G: OpenSearch();            e.Handled = true; return;   // the same box takes a date
                    // Ctrl+comma: App Settings (AppSettings.cs), the settings key the family shares.
                    // Only plain Ctrl reaches this switch, and it returns, so the bare comma below
                    // (previous month, week or day) never sees it, even with focus in a text box.
                    case Key.OemComma: ShowAppSettings(); e.Handled = true; return;
                    // A text box keeps its own Ctrl+Z, and an open editor holds a copy of the row
                    // an undo might rewrite, so calendar undo waits until neither is in the way.
                    case Key.Z when !TypingInField() && !editingAppointment: UndoRedo(undo: true);  e.Handled = true; return;
                    case Key.Y when !TypingInField() && !editingAppointment: UndoRedo(undo: false); e.Handled = true; return;
                }
                return;
            }

            // Escape closes whatever is on top, and is allowed even mid-typing: bailing out of a
            // half-filled form is exactly when you press it.
            if (e.Key == Key.Escape)
            {
                switch (ShortcutKeyPolicy.Escape(FieldReminder.IsDropDownOpen || FieldZone.IsDropDownOpen,
                    ShortcutsOverlay.Visibility == Visibility.Visible, AboutOverlay.Visibility == Visibility.Visible, _sidebarOpen))
                {
                    // Not handled, so the ComboBox gets the paired KeyDown and closes its own list.
                    case EscapeAction.LeaveToDropDown: return;
                    case EscapeAction.CloseShortcuts: FadeOverlayOut(ShortcutsOverlay); break;
                    case EscapeAction.CloseAbout: AboutClose_Click(this, new RoutedEventArgs()); break;
                    case EscapeAction.CloseSidebar: CloseSidebar(); break;
                }
                e.Handled = true;
                return;
            }

            // A focused dropdown or check box in the editor keeps its letters and arrows too.
            var focused = Keyboard.FocusedElement;
            if (ShortcutKeyPolicy.BareKeyBelongsToFocus(focused,
                    focused is DependencyObject d && EditorScroll.IsAncestorOf(d), e.Key))
                return;

            // A focused day or time slot uses the arrows to move between days and slots
            // (Views/CalendarKeyboard.cs); this preview handler runs first, so it must step aside
            // or Left/Right would page the calendar instead.
            if ((e.Key == Key.Left || e.Key == Key.Right) &&
                (Keyboard.FocusedElement is Views.CalendarKeyboard.DayBorder ||
                 Keyboard.FocusedElement is Views.CalendarKeyboard.SlotCanvas ||
                 Keyboard.FocusedElement is Views.YearView.DayCellGrid))
                return;

            switch (e.Key)
            {
                case Key.N:      _calendar.NewAtAnchor(); break;
                case Key.Q:      OpenQuickAdd(); break;
                case Key.O:      OpenFreeTime(); break;
                case Key.T:      _calendar.GoToday(); break;

                case Key.Left:
                case Key.OemComma:  _calendar.Move(-1); break;
                case Key.Right:
                case Key.OemPeriod: _calendar.Move(1); break;

                case Key.M:
                case Key.D1: _calendar.SelectView("Month");  break;
                case Key.W:
                case Key.D2: _calendar.SelectView("Week");   break;
                case Key.D:
                case Key.D3: _calendar.SelectView("Day");    break;
                case Key.A:
                case Key.D4: _calendar.SelectView("Agenda"); break;
                case Key.Y:
                case Key.D5: _calendar.SelectView("Year");   break;
                case Key.R:      ToggleMonthMode(); break;

                // F9 is the family's sidebar key (KillerShell alone keeps Alt+B, its F9 is Task Manager).
                case Key.F9:     if (!e.IsRepeat) SidebarToggle_Click(this, new RoutedEventArgs()); break;
                case Key.F5:     _security.ReloadActive(); break;

                // Family standard, and it is the same in every app: F1 is the shortcuts overlay,
                // F12 is About. Killendar had F1 on About until 2026-07-30, which was the odd one
                // out - do not swap these back.
                case Key.F1:     ToggleShortcutsOverlay(); break;
                case Key.F12:    ShowAboutFromKey(); break;

                default: return;   // leave e.Handled alone so anything else still routes normally
            }

            e.Handled = true;
        }

        // A test puts its own here, because the real ones open the browser and end the app.
        private System.Action? _openReleaseNotes = null, _quit = null;

        /// <summary>The same as Exit on the tray icon.</summary>
        private void Quit()
        {
            if (_quit != null) { _quit(); return; }
#if NET48 || WINDOWS
            _tray.Exit();
#else
            ExitForGood();   // Linux/DockList.cs
#endif
        }

        /// <summary>F12 opens About. One overlay at a time, so the F1 keyboard map steps aside first,
        /// the same way the footer version does it (About.cs VersionLabel_Click).</summary>
        private void ShowAboutFromKey()
        {
            bool handled = false;
            CloseShortcutsForAbout(ref handled);
            if (!handled && ShortcutsOverlay.Visibility == Visibility.Visible) ShortcutsOverlay.Visibility = Visibility.Collapsed;
            ShowAboutOverlay();
        }
    }
}

namespace Killendar.Shell
{
    public enum LockedKeyAction { PassThrough, AskToUnlock }

    public enum EscapeAction { None, LeaveToDropDown, CloseShortcuts, CloseAbout, CloseSidebar }

    internal enum EditorAltAction { None, AllDay, Repeat }

    /// <summary>The keys that mean the same in every Killer app.</summary>
    internal enum SharedKey { None, ThemeMenu, LanguageMenu, Quit, Redo, Sync, ReleaseNotes, Lock }

    /// <summary>The decisions behind the window's key routing, kept free of controls so they can be
    /// tested without a window.</summary>
    internal static class ShortcutKeyPolicy
    {
        /// <summary>True for a plain Ctrl chord, the modifier set every Ctrl shortcut in the
        /// overlay list declares.</summary>
        internal static bool PlainCtrl(ModifierKeys modifiers)
            => modifiers == ModifierKeys.Control;

        /// <summary>Which of the shared keys this is. <paramref name="key"/> is the real key, which an Alt chord has in SystemKey.</summary>
        internal static SharedKey Shared(Key key, ModifierKeys modifiers) => (modifiers, key) switch
        {
            (ModifierKeys.Control, Key.Q) => SharedKey.Quit,
            (ModifierKeys.Shift, Key.F12) => SharedKey.ReleaseNotes,
            (ModifierKeys.Alt | ModifierKeys.Shift, Key.K) => SharedKey.ThemeMenu,
            (ModifierKeys.Alt | ModifierKeys.Shift, Key.J) => SharedKey.LanguageMenu,
            (ModifierKeys.Alt | ModifierKeys.Shift, Key.Y) => SharedKey.Sync,
            (ModifierKeys.Control | ModifierKeys.Shift, Key.Z) => SharedKey.Redo,
            (ModifierKeys.Control | ModifierKeys.Shift, Key.U) => SharedKey.Lock,
            _ => SharedKey.None,
        };

        /// <summary>The app size a Ctrl+Shift chord asks for, or null when the key is not one of
        /// the app size keys: Plus and Minus step it by 5%, 0 puts it back to 100%.</summary>
        internal static double? AppSize(Key key, ModifierKeys modifiers, double current)
            => modifiers != (ModifierKeys.Control | ModifierKeys.Shift) ? null : key switch
            {
                Key.OemPlus or Key.Add => current + 0.05,
                Key.OemMinus or Key.Subtract => current - 0.05,
                Key.D0 or Key.NumPad0 => 1.0,
                _ => null,
            };

        /// <summary>The editor's Alt+A and Alt+R chords, with Alt alone held. Alt+R needs the
        /// repeat button to be shown and enabled: it is hidden while one occurrence is edited,
        /// and a pattern must not land on a single date.</summary>
        internal static EditorAltAction EditorAlt(Key systemKey, ModifierKeys modifiers, bool repeatAvailable)
        {
            if (modifiers != ModifierKeys.Alt) return EditorAltAction.None;
            if (systemKey == Key.A) return EditorAltAction.AllDay;
            if (systemKey == Key.R && repeatAvailable) return EditorAltAction.Repeat;
            return EditorAltAction.None;
        }

        /// <summary>The appointment a focused chip stands for, when it is one of this Killendar's.
        /// Another Killendar's appointment is read only, so it names none.</summary>
        internal static Models.CalendarEvent? FocusedAppointment(object? focused)
            => focused is Views.CalendarChrome.ChipBorder { Tag: Models.CalendarEvent ev } && ev.SourceCalendar.Length == 0
                ? ev : null;

        /// <summary>What Escape closes: whatever is on top. An overlay covers everything, and an
        /// open dropdown in the editor covers the panel it sits in.</summary>
        internal static EscapeAction Escape(bool dropDownOpen, bool shortcutsVisible, bool aboutVisible, bool sidebarOpen)
        {
            if (shortcutsVisible) return EscapeAction.CloseShortcuts;
            if (aboutVisible) return EscapeAction.CloseAbout;
            if (dropDownOpen) return EscapeAction.LeaveToDropDown;
            if (sidebarOpen) return EscapeAction.CloseSidebar;
            return EscapeAction.None;
        }

        /// <summary>True when a bare key belongs to the focused control rather than to a calendar
        /// shortcut. <paramref name="inEditor"/> says the control sits in the appointment editor.</summary>
        internal static bool BareKeyBelongsToFocus(object? focused, bool inEditor, Key key)
        {
            if (focused is TextBox || focused is PasswordBox) return true;
            // A dropdown searches its items by letter (an open list's items live in a popup, so
            // they are not inside the editor's tree); a check box or chip in the editor uses the
            // arrows to move between its neighbors.
            bool owner = focused is ComboBox || focused is ComboBoxItem ||
                         (inEditor && focused is ToggleButton);
            return owner && (key is >= Key.A and <= Key.Z || key is >= Key.D0 and <= Key.D9 ||
                             key is Key.Left or Key.Right or Key.OemComma or Key.OemPeriod);
        }
    }

    internal static class LockedKeyPolicy
    {
        /// <summary>What a key press does while the window is locked. A declined prompt must not trap
        /// keyboard users: Tab, Shift+Tab, Space and Enter reach the title-bar buttons (and the modifier
        /// press that starts Shift+Tab), and the window menu keys Alt+F4 and Alt+Space are never taken.
        /// Anything else still asks for the password.</summary>
        internal static LockedKeyAction Decide(bool isLocked, bool declined, Key key,
            Key systemKey, ModifierKeys modifiers)
        {
            if (!isLocked) return LockedKeyAction.PassThrough;
            var real = key == Key.System ? systemKey : key;
            if (key == Key.System &&
                (real == Key.F4 || real == Key.Space))
                return LockedKeyAction.PassThrough;
            if (!declined) return LockedKeyAction.AskToUnlock;
            switch (real)
            {
                case Key.LeftShift: case Key.RightShift:
                case Key.LeftCtrl: case Key.RightCtrl:
                case Key.LeftAlt: case Key.RightAlt:
                    return LockedKeyAction.PassThrough;
                case Key.Tab: case Key.Space: case Key.Enter:
                    bool plain = (modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0;
                    return plain ? LockedKeyAction.PassThrough : LockedKeyAction.AskToUnlock;
                default:
                    return LockedKeyAction.AskToUnlock;
            }
        }
    }
}

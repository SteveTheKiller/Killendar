using System.Windows.Media;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Killendar.Controls;
using Killendar.Services;

namespace Killendar.Features
{
    /// <summary>
    /// Import and export in every format Killendar speaks - .ics both ways, CSV both ways, .eml
    /// invites in, HTML out - plus the export scope flyout (whole calendar or a date range) and
    /// the warning that an export leaves an encrypted Killendar's contents in a plain text file.
    /// Which format runs is decided by the FILE's extension, both directions: the picker's filter
    /// combo already communicates the choices, so there is no separate format UI to keep in step.
    /// (Named for the days it spoke only iCalendar.)
    /// </summary>
    internal sealed class IcsTransfer
    {
        private const string SuppressExportWarningKey = "SuppressPlaintextExportWarning";

        private readonly ICalendarHost _host;
        private readonly EventStore _store;

        internal IcsTransfer(ICalendarHost host, EventStore store)
        {
            _host = host;
            _store = store;
        }

        internal void Import()
        {
            // Themed picker rather than Microsoft.Win32.OpenFileDialog, which ignores the theme.
            var dlg = new FileDialog(FileDialogMode.Open)
            {
                Title = _host.Loc("Str_Dlg_ImportTitle"),
                Filter = _host.Loc("Str_Dlg_ImportFilter"),
                CheckFileExists = true
            };
            if (dlg.ShowDialog(_host.Window) != true) return;

            Import(dlg.FileName);
        }

        /// <summary>
        /// Reads, plans and writes an import. Reading and writing run on a worker thread while the
        /// host waits, so a large file never freezes the window and can be canceled; nothing is
        /// written until the whole file has been read and, when something in it would be skipped
        /// or lost, the user has agreed. A canceled or failed import changes nothing.
        /// </summary>
        internal void Import(string path)
        {
            try
            {
                using var cancel = new CancellationTokenSource();
                var reading = Task.Run(() => CalendarImport.Read(path, Path.GetExtension(path), cancel.Token), cancel.Token);
                if (_host.WaitOrCancel(string.Format(_host.Loc("Str_Imp_Reading"), Path.GetFileName(path)), reading))
                    cancel.Cancel();
                CalendarImport source;
                try { source = reading.GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { Stopped(); return; }

                if (source.Refusal != null)
                {
                    _host.SetStatus(_host.Loc(source.Refusal));
                    return;
                }

                // Back on the window's thread: compare against the calendar as it is now.
                var plan = source.Plan(_store);
                if (source.Asks(plan) && !_host.ConfirmImport(source.Question(plan, _host.Loc), source.Details(plan, _host.Loc)))
                {
                    Stopped();
                    return;
                }

                if (plan.HasWork)
                {
                    var writing = Task.Run(() => _store.WriteImport(plan, cancel.Token), cancel.Token);
                    if (_host.WaitOrCancel(plan.ChangesExisting
                            ? string.Format(_host.Loc("Str_Imp_Applying"), plan.Fresh.Count + plan.NewerInvites + plan.Cancellations)
                            : string.Format(_host.Loc("Str_Imp_Saving"), plan.Fresh.Count), writing))
                        cancel.Cancel();
                    try { writing.GetAwaiter().GetResult(); }
                    catch (OperationCanceledException) { Stopped(); return; }
                    _store.PublishImport(plan);
                }

                _host.SetStatus(source.Summary(plan, _host.Loc));
            }
            catch (Exception ex)
            {
                _host.SetStatus(CalendarImport.Failure(ex, _host.Loc));
            }
        }

        private void Stopped() => _host.SetStatus(_host.Loc("Str_Status_ImportStopped"));

        // ── Export: scope flyout, then the picker, then the format the extension names ──

        private Popup?        _scopePopup;
        private ToggleButton  _chipWhole = null!, _chipRange = null!;
        private TextBox       _fromBox   = null!, _toBox     = null!;
        private StackPanel    _rangeRow  = null!;
        private TextBlock     _rangeHint = null!;

        internal void Export()
        {
            if (_store.Events.Count == 0)
            {
                _host.SetStatus(_host.Loc("Str_Status_NothingToExport"));
                return;
            }

            if (_scopePopup == null) BuildScopePopup();

            // Defaults reset on every open: neither chip lit, range row hidden, range boxes
            // seeded with the current month so picking "Date range" starts from something
            // sensible rather than blanks.
            var today = DateTime.Today;
            var first = new DateTime(today.Year, today.Month, 1);
            _fromBox.Text = DateFormatManager.Format(first);
            _toBox.Text   = DateFormatManager.Format(first.AddMonths(1).AddDays(-1));
            _chipWhole.IsChecked  = false;
            _chipRange.IsChecked  = false;
            _rangeRow.Visibility  = Visibility.Collapsed;
            _rangeHint.Visibility = Visibility.Collapsed;

            // Top-left corner of the content pane, mirroring the rail flyouts' bottom-left -
            // one place, inside the window, clear of the toolbar (FlyoutPlacement.cs).
            FlyoutPlacement.AttachTopLeft(_scopePopup!);
            // The card stands 8 px in from both edges, and around it is the room its shadow needs.
            bool mirrored = (_scopePopup!.PlacementTarget as FrameworkElement)?.FlowDirection == FlowDirection.RightToLeft;
            _scopePopup.HorizontalOffset = mirrored ? Room.Right - 8 : 8 - Room.Left;
            _scopePopup.VerticalOffset = 8 - Room.Top;
            _scopePopup.IsOpen = true;
        }

        private void BuildScopePopup()
        {
            // The family's card (FlyoutCard in Controls.xaml). Its shadow is on a border of its own, or the words would be
            // drawn through the effect.
            var shadow = Card();
            shadow.IsHitTestVisible = false;
            var grain = new Border();
            grain.SetResourceReference(FrameworkElement.StyleProperty, "FlyoutGrain");

            // Two buttons, no separate confirm (2026-07-31): "Whole calendar" goes
            // straight to the save dialog; "Date range" reveals the from/to boxes, and Enter in
            // either box proceeds - the dates are the only reason range cannot be one click too.
            _chipWhole = Chip("Str_Exp_Whole");
            _chipRange = Chip("Str_Exp_Range");
            _chipWhole.Click += (_, _) =>
            {
                _chipWhole.IsChecked = true;
                _chipRange.IsChecked = false;
                ConfirmWhole();
            };
            _chipRange.Click += (_, _) =>
            {
                _chipWhole.IsChecked = false;
                _chipRange.IsChecked = true;
                _rangeRow.Visibility = Visibility.Visible;
                _fromBox.Focus();
                _fromBox.SelectAll();
            };

            var chips = new StackPanel { Orientation = Orientation.Horizontal };
            chips.Children.Add(_chipWhole);
            chips.Children.Add(_chipRange);

            _fromBox = DateBox();
            _toBox   = DateBox();
            _fromBox.KeyDown += RangeBox_KeyDown;
            _toBox.KeyDown   += RangeBox_KeyDown;
            _rangeRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 10, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _rangeRow.Children.Add(FieldLabel("Str_Exp_From"));
            _rangeRow.Children.Add(_fromBox);
            _rangeRow.Children.Add(FieldLabel("Str_Exp_To"));
            _rangeRow.Children.Add(_toBox);

            _rangeHint = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _rangeHint.SetResourceReference(TextBlock.ForegroundProperty, "DangerRed");
            _rangeHint.SetResourceReference(TextBlock.TextProperty, "Str_Exp_BadRange");

            var panel = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
            // First, because Whole calendar exports on the click: the web page's layout and what
            // private details it carries are chosen before (HtmlOptions, remembered).
            panel.Children.Add(PageOptions());
            panel.Children.Add(chips);
            panel.Children.Add(_rangeRow);
            panel.Children.Add(_rangeHint);

            var content = Card();
            content.Effect = null;
            var inner = new Grid();
            inner.Children.Add(grain);
            inner.Children.Add(panel);
            content.Child = inner;

            var host = new Grid { Margin = Room };
            host.Children.Add(shadow);
            host.Children.Add(content);
            // Windows 98's raised edge. The other themes have no thickness for it.
            foreach (var (edge, inset) in new[] { ("MenuBevelLight", true), ("MenuBevelDark", true), ("MenuBevel2Light", false), ("MenuBevel2Dark", false) })
            {
                var bevel = new Border { IsHitTestVisible = false };
                bevel.SetResourceReference(Border.BorderBrushProperty, edge + "Brush");
                bevel.SetResourceReference(Border.BorderThicknessProperty, edge + "Thickness");
                if (inset) bevel.SetResourceReference(FrameworkElement.MarginProperty, "MenuBevelInnerMargin");
                host.Children.Add(bevel);
            }

            _scopePopup = new Popup
            {
                Child = host,
                Placement = PlacementMode.Bottom,
                VerticalOffset = 4,
                StaysOpen = false,
                AllowsTransparency = true
            };
        }

        /// <summary>What FlyoutCard leaves around it for its shadow.</summary>
        private static readonly Thickness Room = new(22, 18, 22, 26);

        private static Border Card()
        {
            var card = new Border { Margin = new Thickness(0) };
            card.SetResourceReference(FrameworkElement.StyleProperty, "FlyoutCard");
            return card;
        }

        private static ToggleButton Chip(string key)
        {
            var chip = new ToggleButton { Margin = new Thickness(0, 0, 6, 0) };
            chip.SetResourceReference(FrameworkElement.StyleProperty, "ChipToggle");
            chip.SetResourceReference(ContentControl.ContentProperty, key);
            return chip;
        }

        private static TextBox DateBox()
        {
            var box = new TextBox
            {
                Width = 96,
                Height = 26,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
                ToolTip = DateFormatManager.Hint
            };
            box.SetResourceReference(FrameworkElement.StyleProperty, "DarkTextBox");
            return box;
        }

        /// <summary>Layout and private details for an .html export, saved as they change.</summary>
        private StackPanel PageOptions()
        {
            var options = HtmlOptions.Parse(Settings.Get(HtmlOptions.Setting));
            var section = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var head = FieldLabel("Str_Exp_PageHead");
            head.Margin = new Thickness(0, 0, 0, 4);
            section.Children.Add(head);

            var layouts = new WrapPanel();
            foreach (var (layout, key) in new[] { (HtmlLayout.Month, "Str_View_Month"), (HtmlLayout.Week, "Str_View_Week"),
                                                  (HtmlLayout.Day, "Str_View_Day"), (HtmlLayout.Agenda, "Str_View_Agenda") })
            {
                var choice = new RadioButton { GroupName = "HtmlLayout", IsChecked = options.Layout == layout, Margin = new Thickness(0, 0, 12, 2) };
                choice.SetResourceReference(ContentControl.ContentProperty, key);
                choice.SetResourceReference(FrameworkElement.StyleProperty, "ThemeRadio");
                choice.Checked += (_, _) => { options.Layout = layout; Settings.Set(HtmlOptions.Setting, options.ToSetting()); };
                layouts.Children.Add(choice);
            }
            section.Children.Add(layouts);

            foreach (var (key, get, set) in new (string, Func<bool>, Action<bool>)[]
            {
                ("Str_Exp_IncLocations", () => options.Locations, v => options.Locations = v),
                ("Str_Exp_IncDescriptions", () => options.Descriptions, v => options.Descriptions = v),
                ("Str_Exp_IncAttendees", () => options.Attendees, v => options.Attendees = v),
            })
            {
                var tick = new CheckBox { IsChecked = get(), Margin = new Thickness(0, 2, 0, 0) };
                tick.SetResourceReference(ContentControl.ContentProperty, key);
                tick.Click += (_, _) => { set(tick.IsChecked == true); Settings.Set(HtmlOptions.Setting, options.ToSetting()); };
                section.Children.Add(tick);
            }
            return section;
        }

        private static TextBlock FieldLabel(string key)
        {
            var lbl = new TextBlock
            {
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            lbl.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            lbl.SetResourceReference(TextBlock.TextProperty, key);
            return lbl;
        }

        private void ConfirmWhole()
        {
            _scopePopup!.IsOpen = false;
            RunExport(DateTime.Today, DateTime.Today.AddDays(1), whole: true);
        }

        private void RangeBox_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            ConfirmRange();
        }

        private void ConfirmRange()
        {
            if (!DateFormatManager.TryParse((_fromBox.Text ?? "").Trim(), out var f) ||
                !DateFormatManager.TryParse((_toBox.Text ?? "").Trim(),   out var t) ||
                t.Date < f.Date)
            {
                _rangeHint.Visibility = Visibility.Visible;
                return;
            }

            _scopePopup!.IsOpen = false;
            RunExport(f.Date, t.Date == DateTime.MaxValue.Date ? DateTime.MaxValue : t.Date.AddDays(1), whole: false);
        }

        private void RunExport(DateTime from, DateTime toEx, bool whole)
        {
            if (!ConfirmPlaintextExport()) return;

            var dlg = new FileDialog(FileDialogMode.Save)
            {
                Title = _host.Loc("Str_Dlg_ExportTitle"),
                Filter = _host.Loc("Str_Dlg_ExportFilter"),
                FileName = CalendarExport.SuggestedName(DateTime.Today),
                DefaultExt = ".ics"
            };
            if (dlg.ShowDialog(_host.Window) != true) return;

            try
            {
                var export = new CalendarExport(_store, _host.Loc).Prepare(Path.GetExtension(dlg.FileName), from, toEx, whole);
                if (export.EndlessUntil is { } lastDay && !ConfirmExport(string.Format(_host.Loc("Str_Exp_ForeverRange"),
                        DateFormatManager.Format(export.From), DateFormatManager.Format(lastDay)))) return;
                if (export.MarksFormulas && !ConfirmExport(_host.Loc("Str_Exp_CsvSafety"))) return;
                int zoneFallbacks = export.Write(dlg.FileName, HtmlOptions.Parse(Settings.Get(HtmlOptions.Setting)));
                _host.SetStatus(CalendarExport.Done(_host.Loc, export.Rows.Count, zoneFallbacks));
            }
            catch (Exception ex)
            {
                _host.SetStatus(string.Format(_host.Loc("Str_Status_ExportFailed"), ex.Message));
            }
        }

        private bool ConfirmExport(string body)
        {
            var warning = new ConfirmDialog(_host.Loc("Str_Dlg_ExportTitle"), body, _host.Loc("Str_Btn_Export"), _host.Loc("Str_Btn_Cancel")) { Owner = _host.Window };
            warning.ShowDialog();
            return warning.Confirmed;
        }

        /// <summary>
        /// An .ics file is plain text, so exporting from an encrypted Killendar hands out everything
        /// the password was protecting. Warned before the picker - the question is whether to export
        /// at all, not where to put it - with a "Don't remind me again" box. A plaintext Killendar
        /// never sees this: there is nothing to undo. False only when the user cancels.
        /// </summary>
        private bool ConfirmPlaintextExport()
        {
            if (!_store.HasPassword) return true;
            if (Settings.Get(SuppressExportWarningKey) == "1") return true;

            var dlg = new ConfirmDialog(
                _host.Loc("Str_Exp_WarnHead"),
                _host.Loc("Str_Exp_WarnBody"),
                _host.Loc("Str_Btn_Export"),
                _host.Loc("Str_Btn_Cancel"),
                check1Label: _host.Loc("Str_Exp_WarnCheck")) { Owner = _host.Window };
            dlg.ShowDialog();

            // Only remember the choice if the export actually went ahead. Ticking the box and then
            // canceling means "not this time", not "never warn me again".
            if (!dlg.Confirmed) return false;
            if (dlg.Check1Checked) Settings.Set(SuppressExportWarningKey, "1");
            return true;
        }
    }
}

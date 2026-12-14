using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>What goes out and as what: all of it or some dates, as a calendar file, a spreadsheet or a web
    /// page, to another app or into a folder.</summary>
    internal sealed class ExportPage : Page
    {
        private static readonly string[] Formats = [".ics", ".csv", ".html"];

        private readonly HtmlOptions _page = HtmlOptions.Parse(Settings.Get(HtmlOptions.Setting));
        private readonly TextBlock _wrong;
        private bool _whole = true;
        private string _format = Formats[0];
        private DateTime _from, _to;

        internal ExportPage(AppView app) : base(app)
        {
            _wrong = Wrong();
            _from = new(app.Today.Year, app.Today.Month, 1);
            _to = _from.AddMonths(1).AddDays(-1);
            Fill();
        }

        private void Fill()
        {
            _wrong.IsVisible = false;
            (_wrong.Parent as Panel)?.Children.Remove(_wrong);
            var all = new StackPanel { Spacing = 6 };
            WrapPanel Row(params Control[] chips) { var row = Chips(); row.Margin = new(0, 10, 0, 0); row.Children.AddRange(chips); return row; }
            Control Pick(string icon, string text, string name, bool isOn, Action action) => K.Chip(text, isOn, () => { action(); Fill(); }, icon, name);

            all.Children.Add(Row(Pick("month", "", W["Exp_Whole"], _whole, () => _whole = true), Pick("range", "", W["Exp_Range"], !_whole, () => _whole = false)));
            if (!_whole)
            {
                var dates = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 8, Margin = new(0, 4, 0, 0) };
                Control Day(string key, DateTime day, Action<DateTime> changed) => new StackPanel
                {
                    Spacing = 4,
                    Children = { K.Text(W[key], 12.5, "MutedTextBrush"), Choose(W[key], DateFormatManager.Format(day), () => Pickers.Date(App, W[key], day, to => { changed(to); Fill(); })) },
                };
                var until = Day("Exp_To", _to, day => _to = day);
                Grid.SetColumn(until, 1);
                dates.Children.AddRange([Day("Exp_From", _from, day => _from = day), until]);
                all.Children.Add(dates);
            }
            all.Children.Add(Row([.. Formats.Select((format, i) => Pick(i switch { 0 => "month", 1 => "table", _ => "page" }, format[1..].ToUpperInvariant(), NameOf(i), format == _format, () => _format = format))]));
            if (_format == ".html") FillPage(all, Row);
            all.Children.Add(_wrong);

            var ways = new Grid { ColumnDefinitions = new(App.Host.Share == null ? "*" : "*,*"), ColumnSpacing = 8, Margin = new(0, 18, 0, 0) };
            ways.Children.Add(K.Primary("export", W["Phone_SaveCopy"], () => _ = Run(Save)));
            if (App.Host.Share is { } share)
            {
                var main = K.Primary("share", W["Phone_Share"], () => _ = Run(path => { share(path, Transfer.TypeOf(path)); return Task.FromResult(true); }));
                Grid.SetColumn(main, 1);
                ways.Children.Add(main);
            }
            all.Children.Add(ways);
            Child = Titled(W["Dlg_ExportTitle"], all);
        }

        // What the Windows app's file picker calls it, without the ending: "CSV files (*.csv)|*.csv".
        private string NameOf(int format) => Regex.Replace(W["Dlg_ExportFilter"].Split('|')[format * 2], @"\s*[(（].*$", "");

        private void FillPage(StackPanel all, Func<Control[], WrapPanel> row)
        {
            void Remember() => Settings.Set(HtmlOptions.Setting, _page.ToSetting());
            all.Children.Add(Heading(W["Exp_PageHead"]));
            all.Children.Add(row([.. Enum.GetValues<HtmlLayout>().Select(layout => K.Chip("", layout == _page.Layout, () => { _page.Layout = layout; Remember(); Fill(); }, layout.ToString().ToLowerInvariant(), W["View_" + layout]))]));
            void Switch(string key, bool on, Action<bool> changed) => all.Children.Add(Line(W[key], null, K.Switch(on, W[key], to => { changed(to); Remember(); })));
            Switch("Exp_IncLocations", _page.Locations, on => _page.Locations = on);
            Switch("Exp_IncDescriptions", _page.Descriptions, on => _page.Descriptions = on);
            Switch("Exp_IncAttendees", _page.Attendees, on => _page.Attendees = on);
        }

        // Makes the file and gives it to whoever it is for, who says whether it arrived.
        private async Task Run(Func<string, Task<bool>> give)
        {
            if (!_whole && _to < _from) { _wrong.Say(W["Exp_BadRange"]); return; }
            if (!await Transfer.MayLeave(App)) return;
            var end = _to == DateTime.MaxValue.Date ? DateTime.MaxValue : _to.AddDays(1);
            CalendarExport.Ready? ready = null;
            void Failed(Exception ex) => App.Toast(W.Of("Status_ExportFailed", ex.Message));
            await App.Work(() => ready = new CalendarExport(App.Store, Text).Prepare(_format, _from, end, _whole), () => { }, Failed);
            if (ready == null || !App.Store.IsOpen) return;
            if (ready.Rows.Count == 0) { App.Toast(W["Status_NothingToExport"]); return; }
            if (ready.EndlessUntil is { } last && !await Ask(W.Of("Exp_ForeverRange", DateFormatManager.Format(ready.From), DateFormatManager.Format(last)))) return;
            if (ready.MarksFormulas && !await Ask(W["Exp_CsvSafety"])) return;

            string path = Transfer.ToShare(App, CalendarExport.SuggestedName(App.Today, _format));
            int? inUtc = null;
            await App.Work(() => inUtc = ready.Write(path, _page), () => { }, Failed);
            if (inUtc is not { } count) return;
            try { if (!await give(path)) return; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { App.Host.Log(ex); Failed(ex); return; }
            App.Close(this);
            App.Toast(CalendarExport.Done(Text, ready.Rows.Count, count));
        }

        private string Text(string key) => W.Find(key) ?? key;

        private Task<bool> Ask(string body) => Dialogs.Ask(App, W["Dlg_ExportTitle"], body, "out", W["Btn_Export"]);

        private async Task<bool> Save(string path)
        {
            if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } files) return false;
            // Android puts the ending after whatever name it is given.
            var to = await files.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = System.IO.Path.GetFileNameWithoutExtension(path), DefaultExtension = _format[1..] });
            if (to == null) return false;
            await using var target = await to.OpenWriteAsync();
            await using var from = File.OpenRead(path);
            await from.CopyToAsync(target);
            return true;
        }
    }
}

using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Killendar.Models;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>Takes in files that were picked or that another app sent, and hands files on. Appointments
    /// go into the open Killendar, and a Killendar becomes a file of its own.</summary>
    internal static class Transfer
    {
        internal static async Task Pick(AppView app)
        {
            if (TopLevel.GetTopLevel(app)?.StorageProvider is not { } files) return;
            // Android knows calendar files under so many types that a filter would hide some.
            var picked = await files.OpenFilePickerAsync(new FilePickerOpenOptions { Title = app.Kit.W["Dlg_ImportTitle"] });
            if (picked.Count == 0) return;
            await using var from = await picked[0].OpenReadAsync();
            await Receive(app, from, picked[0].Name);
        }

        internal static async Task Receive(AppView app, Stream from, string name)
        {
            string path = Path.Combine(app.Host.CacheFolder, "incoming-" + Guid.NewGuid().ToString("N"));
            try
            {
                await using (var to = File.Create(path)) await from.CopyToAsync(to);
                if (KindOf(path, name) is not { } kind)
                {
                    await using (var copy = File.OpenRead(path)) await FilesPage.Receive(app, copy, name);
                    File.Delete(path);
                    return;
                }
                app.Waiting.Enqueue((path, kind));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Host.Log(ex);
                File.Delete(path);
                app.Toast(app.Kit.W.Of("Status_ImportFailed", ex.Message));
                return;
            }
            await TakeWaiting(app);
        }

        // The ending that says how to read it, or null for what can only be a Killendar.
        private static string? KindOf(string path, string name)
        {
            string ending = Path.GetExtension(name).ToLowerInvariant();
            if (ending is ".ics" or ".csv" or ".eml") return ending;
            if (ending == EventStore.Extension) return null;
            byte[] start = new byte[64];
            using var file = File.OpenRead(path);
            int read = file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
            return Encoding.UTF8.GetString(start, 0, read).TrimStart('﻿', ' ', '\r', '\n').StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase) ? ".ics" : null;
        }

        /// <summary>Takes in what came while no Killendar was open or something else was going on.</summary>
        internal static async Task TakeWaiting(AppView app)
        {
            while (app.Store.IsOpen && !app.IsWorking && !app.IsImporting && app.Waiting.TryDequeue(out var file))
            {
                app.IsImporting = true;
                bool taken = true;
                try { taken = await Import(app, file.Path, file.Kind); }
                finally
                {
                    app.IsImporting = false;
                    if (taken) File.Delete(file.Path);
                    else app.Waiting.Enqueue(file);   // the password comes first
                }
            }
        }

        // ---- Out ----

        /// <summary>Where a file for another app is made. The other app reads it after this one is out of
        /// sight, so it stays until the next one.</summary>
        internal static string SharedFolder(Host host) => Path.Combine(host.CacheFolder, "shared");

        internal static string ToShare(AppView app, string name)
        {
            string folder = SharedFolder(app.Host);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            return Path.Combine(Directory.CreateDirectory(folder).FullName, name);
        }

        internal static string TypeOf(string path) => Path.GetExtension(path) switch { ".ics" => "text/calendar", ".csv" => "text/csv", ".html" => "text/html", _ => "application/octet-stream" };

        /// <summary>What leaves an encrypted Killendar can be read by anyone, which is said first. As in the
        /// Windows app, not to be reminded again only counts when it did go out.</summary>
        internal static async Task<bool> MayLeave(AppView app)
        {
            const string quiet = "SuppressPlaintextExportWarning";
            if (!app.Store.HasPassword || Options.Is(quiet)) return true;
            var (k, w) = (app.Kit, app.Kit.W);
            var done = new TaskCompletionSource<bool>();
            bool yes = false, never = false;
            Dialog dialog = null!;
            string check = w["Exp_WarnCheck"];
            var toggle = k.Switch(false, check, on => never = on);
            var row = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14, Margin = new(4, 10, 4, 0), Children = { k.Text(check, 15), toggle } };
            Grid.SetColumn(toggle, 1);
            dialog = Dialogs.Custom(app, w["Exp_WarnHead"], new StackPanel
            {
                Children = { row, Dialogs.Answers(Dialogs.Cancel(app, () => app.Close(dialog)), k.Act("out", w["Btn_Export"],() => { yes = true; app.Close(dialog); })) },
            }, w["Exp_WarnBody"], () => done.TrySetResult(yes));
            if (!await done.Task) return false;
            if (never) Options.Set(quiet, true);
            return true;
        }

        /// <summary>Hands on one appointment, a repeating one with all that was changed about single dates.</summary>
        internal static async Task Share(AppView app, CalendarEvent one)
        {
            if (app.Host.Share is not { } share || !await MayLeave(app)) return;
            var key = one.IsOverride ? one.SeriesKey : one.Id;
            var rows = app.Store.Events.Where(e => e.Id == key || (e.IsOverride && e.SeriesKey == key)).ToList();
            try
            {
                string name = Calendars.Clean(app.Calendar.TitleOf(one));
                string path = ToShare(app, (name.Length == 0 ? "Killendar" : name[..Math.Min(name.Length, 60)]) + ".ics");
                IcsService.ExportToFile(rows, path);
                share(path, TypeOf(path));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { app.Host.Log(ex); app.Toast(app.Kit.W.Of("Status_ExportFailed", ex.Message)); }
        }

        // ---- In ----

        // False when the Killendar was locked in the middle of it.
        private static async Task<bool> Import(AppView app, string path, string kind)
        {
            var w = app.Kit.W;
            string Text(string key) => w.Find(key) ?? key;
            CalendarImport? source = null;
            void Failed(Exception ex) => app.Toast(CalendarImport.Failure(ex, Text));
            await app.Work(() => source = CalendarImport.Read(path, kind, CancellationToken.None), () => { }, Failed);
            if (source == null) return true;
            if (source.Refusal != null) { app.Toast(Text(source.Refusal)); return true; }
            if (!app.Store.IsOpen) return false;

            var plan = source.Plan(app.Store);
            if (source.Asks(plan))
            {
                bool yes = await Dialogs.Ask(app, source.Question(plan, Text), source.Details(plan, Text), "import", w["Btn_Import"]);
                if (!app.Store.IsOpen) return false;
                if (!yes) return true;
            }
            if (!plan.HasWork) { app.Toast(source.Summary(plan, Text)); return true; }
            await app.Work(() => app.Store.WriteImport(plan, CancellationToken.None), () =>
            {
                app.Store.PublishImport(plan);
                // One appointment is shown where it is.
                if (plan.Fresh.Count == 1) app.Calendar.Show(app.Calendar.Kind, plan.Fresh[0].Start.Date);
                else app.Calendar.Refresh();
                app.Toast(source.Summary(plan, Text));
            }, Failed);
            return true;
        }
    }
}

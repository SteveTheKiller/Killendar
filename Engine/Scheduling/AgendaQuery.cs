using System;
using System.Linq;

namespace Killendar.Services
{
    /// <summary>The appointments of a few days, with repeats expanded, in the shape the command
    /// line and the app's command pipe both answer with.</summary>
    internal static class AgendaQuery
    {
        /// <summary>Reads another calendar file without opening it in the app.</summary>
        internal static object[] Read(string database, DateTime from, int days, int limit)
        {
            if (days < 1 || days > 31 || limit < 1 || limit > 100)
                throw new ArgumentException("Invalid agenda bounds");
            var store = new EventStore();
            string? savedDays = null, savedHours = null;
            try
            {
                store.OpenReadOnly(database);
                // The CLI never runs App startup, so the saved work week and the holiday calendar are loaded
                // here; a repeat set to move off days off would otherwise expand against Monday to Friday.
                savedDays = WorkSchedule.FormatDays(WorkSchedule.Days);
                savedHours = WorkSchedule.FormatHours(WorkSchedule.StartHour, WorkSchedule.EndHour);
                WorkSchedule.Load(Settings.Get(WorkSchedule.DaysSetting), Settings.Get(WorkSchedule.HoursSetting));
                Holidays.Load(store, database);
                // GetInRange puts every all-day item of the range first; the agenda reads day by day,
                // so the limit must cut the latest days, not the earliest timed ones.
                return Read(store, from, days, limit);
            }
            finally
            {
                store.Close();
                Holidays.Close();
                if (savedDays != null) WorkSchedule.Load(savedDays, savedHours);
            }
        }

        internal static object[] Read(EventStore store, DateTime from, int days, int limit)
        {
            if (!store.IsOpen || store.IsImporting) throw new InvalidOperationException("Open and unlock Killendar before reading appointments.");
            if (days < 1 || days > 31 || limit < 1 || limit > 100) throw new ArgumentException("Invalid agenda bounds");
            return [.. store.GetInRange(from.Date, from.Date.AddDays(days))
                    .OrderBy(ev => ev.Start.Date).ThenBy(ev => ev.AllDay ? 0 : 1).ThenBy(ev => ev.Start)
                    .Take(limit)
                    .Select(ev => (object)new
                    {
                        id = ev.Id,
                        title = ev.Title,
                        start = ev.Start.ToString("o"),
                        end = ev.End.ToString("o"),
                        allDay = ev.AllDay,
                        location = ev.Location,
                        categories = ev.Categories,
                        recurring = ev.IsSeries || ev.IsOccurrence,
                    })];
        }
    }
}

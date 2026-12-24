using System;
using System.Globalization;
using Killendar.Models;

namespace Killendar.Services
{
    internal static class NominalDuration
    {
        internal static bool HasValue(CalendarEvent ev) => ev.DurationDays > 0;

        /// <summary>True when the length is a time on the series' own clock: a night shift that ends at six
        /// does so in the night of a clock change too. That's how a series on this computer's clock works, and
        /// one that was made on another computer's keeps it. It has no whole days, only the time.</summary>
        internal static bool FollowsClock(CalendarEvent ev) =>
            ev.DurationDays == 0 && ev.DurationTimeTicks > 0 && Recurrence.UsesTimeBasis(ev);

        /// <summary>True when <see cref="EndLocal"/> says when a date ends, and not the length of the first one.</summary>
        internal static bool SaysEnd(CalendarEvent ev) => HasValue(ev) || FollowsClock(ev);

        /// <summary>From one time to another on the series' own clock, or 0.</summary>
        internal static long OnItsClock(CalendarEvent master, DateTime start, DateTime end) =>
            Math.Max(0, (Recurrence.ToTimeBasis(master, end) - Recurrence.ToTimeBasis(master, start)).Ticks);

        internal static DateTime SourceStart(CalendarEvent ev, DateTime localStart)
        {
            if (!Recurrence.UsesTimeBasis(ev)) return DateTime.SpecifyKind(localStart, DateTimeKind.Unspecified);
            if (ev.RepeatAnchor.HasValue && Recurrence.FromTimeBasis(ev, ev.RepeatAnchor.Value) == localStart.ToUniversalTime())
                return ev.RepeatAnchor.Value;
            return Recurrence.ToTimeBasis(ev, localStart);
        }

        internal static DateTime EndAfterStartChange(CalendarEvent ev, DateTime localStart) =>
            EndLocal(ev, SourceStart(ev, localStart));

        internal static DateTime EndLocal(CalendarEvent ev, DateTime nominalStart)
        {
            if (FollowsClock(ev)) return Recurrence.FromTimeBasis(ev, nominalStart.AddTicks(ev.DurationTimeTicks)).ToLocalTime();
            var boundary = nominalStart.AddDays(ev.DurationDays);
            var utc = Recurrence.UsesTimeBasis(ev) ? Recurrence.FromTimeBasis(ev, boundary)
                : DateTime.SpecifyKind(boundary, DateTimeKind.Local).ToUniversalTime();
            return utc.AddTicks(ev.DurationTimeTicks).ToLocalTime();
        }

        internal static long LookBackTicks(CalendarEvent ev, long legacyTicks)
        {
            if (!HasValue(ev)) return legacyTicks;
            long maximum = DateTime.MaxValue.Ticks;
            long days = (long)ev.DurationDays + 2;
            if (days > maximum / TimeSpan.TicksPerDay) return maximum;
            long ticks = days * TimeSpan.TicksPerDay;
            return ev.DurationTimeTicks > maximum - ticks ? maximum : ticks + ev.DurationTimeTicks;
        }

        internal static string Format(CalendarEvent ev)
        {
            if (ev.DurationTimeTicks < 0 || ev.DurationTimeTicks % TimeSpan.TicksPerSecond != 0)
                throw new NotSupportedException("A calendar duration with fractional or negative subday time cannot be exported.");
            // "P1D", "P1DT2H": the time part only when there is one, in the RFC 5545 grammar.
            string days = "P" + ev.DurationDays.ToString(CultureInfo.InvariantCulture) + "D";
            return ev.DurationTimeTicks == 0 ? days
                : days + IcsService.TimeDuration(TimeSpan.FromTicks(ev.DurationTimeTicks)).Substring(1);
        }
    }
}

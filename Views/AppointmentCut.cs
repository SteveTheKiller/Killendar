using System;
using Killendar.Models;

namespace Killendar.Views
{
    /// <summary>
    /// The shape of an appointment: a piece of paper cut by hand, with four straight edges, none of them quite
    /// level. The Windows, Linux and phone apps all cut by it. The whole piece lies inside its box, so two
    /// appointments with a gap between their boxes keep that gap.
    /// </summary>
    internal static class AppointmentCut
    {
        /// <summary>The most a side leans, whatever the size. Words that start further in than this never touch it.</summary>
        internal const double MostLean = 4;

        /// <summary>What an appointment is cut by, so it has the same shape every time it is drawn. The dates of a
        /// series each have their own.</summary>
        internal static int Key(CalendarEvent ev)
        {
            int key = ev.SeriesKey.GetHashCode();
            bool repeats = ev.SeriesId != null || ev.Repeat != RepeatFreq.None;
            return repeats ? key ^ (int)((ev.OccurrenceAnchor ?? ev.Start).Date.Ticks / TimeSpan.TicksPerDay * 7919) : key;
        }

        /// <summary>The corners in a box of this size, x and y each, clockwise from the top at the start.</summary>
        /// <param name="level">The top and bottom are exactly level, where they say when it starts and ends.</param>
        /// <param name="wentBefore">It began before what is shown here, so it is cut straight at its start.</param>
        /// <param name="goesOn">It goes on after what is shown here, so it is cut straight at its end.</param>
        internal static double[] Corners(int key, double wide, double high, bool level = false, bool wentBefore = false, bool goesOn = false)
        {
            uint dice = unchecked((uint)key * 2654435761u);
            dice ^= dice >> 15;
            // From 0.45 to 1 of the most, so no edge ever looks like a mistake.
            double Part(int at) => 0.45 + 0.55 * ((dice >> at & 7) / 7.0);
            bool Coin(int at) => (dice >> at & 1) == 1;

            double lean = Math.Min(wide * 0.05,Math.Min(MostLean, Math.Max(1, high * 0.2)));
            double drift = level ? 0 : Math.Min(2, high * 0.1);
            double start = wentBefore ? 0 : lean * Part(0), end = goesOn ? 0 : lean * Part(3), top = drift * Part(6), foot = drift * Part(9);
            bool startsAtTop = Coin(12), endsAtTop = Coin(13), risesAtTop = Coin(14), risesAtFoot = Coin(15);
            return
            [
                startsAtTop ? 0 : start, risesAtTop ? top : 0,
                endsAtTop ? wide : wide - end, risesAtTop ? 0 : top,
                endsAtTop ? wide - end : wide, risesAtFoot ? high - foot : high,
                startsAtTop ? start : 0, risesAtFoot ? high : high - foot,
            ];
        }
    }
}

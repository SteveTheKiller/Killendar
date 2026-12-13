using System;
using System.Collections.Generic;
using Killendar.Models;

namespace Killendar.Services
{
    /// <summary>
    /// The open Killendar's category names and colors, cached so a view can look one up without a
    /// query per chip.
    ///
    /// Ported from KillerNotes' Tags.cs, which keeps the same split: the definitions live in the
    /// database, so they travel inside the file, and an event's assignment is a comma-separated
    /// list of names on the event itself. Nothing here is persisted. Refresh() runs whenever the store reloads (open, unlock, switch Killendar, or a
    /// definition edit), which is cheap: a handful of rows. Turning a color into a brush is the
    /// host's job.
    /// </summary>
    internal static class CategoryDefinitions
    {
        /// <summary>Color for a name whose definition has been deleted. The assignment is left
        /// alone on purpose in that case, so the event still shows the category, in neutral gray
        /// rather than vanishing silently (KillerNotes' rule).</summary>
        internal const string OrphanHex = "#9A9A9A";

        private static Dictionary<string, string> _defs =
            new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Definitions in the order the store returns them, for the pickers.</summary>
        internal static List<(string Name, string Color)> Order { get; private set; } =
            [];

        /// <summary>Raised when a live preview repoints a color, so the views can repaint without
        /// anything being written. Deliberately NOT raised by Refresh: Refresh runs inside
        /// EventStore.Open(), before the calendar views exist, and every other caller of it
        /// already raises EventStore.Changed straight afterwards.</summary>
        internal static event Action? Previewed;

        /// <summary>Points a category at a color WITHOUT touching the database, so the color
        /// picker can preview live on the calendar the way KillerNotes previews a group title.
        /// Nothing here persists: a Refresh, a commit, or the caller's own revert replaces it.</summary>
        internal static void Preview(string name, string hex)
        {
            _defs[name] = hex;
            Previewed?.Invoke();
        }

        /// <summary>Re-reads the definitions from the open Killendar.</summary>
        internal static void Refresh(EventStore store)
        {
            Order = store.ListCategories();
            var defs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var def in Order) defs[def.Name] = def.Color;
            _defs = defs;
        }

        /// <summary>Hex for a defined category, or the orphan gray for one that is assigned to an
        /// event but no longer defined.</summary>
        internal static string HexOf(string name) =>
            _defs.TryGetValue(name, out string? hex) ? hex : OrphanHex;

        /// <summary>The category that paints an event: the first one assigned. An event with no
        /// categories returns null and keeps the plain themed look.</summary>
        internal static string? PrimaryOf(CalendarEvent ev)
        {
            var names = EventStore.SplitCategories(ev.Categories);
            return names.Count > 0 ? names[0] : null;
        }
    }
}

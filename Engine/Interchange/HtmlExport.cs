using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Killendar.Models;

namespace Killendar.Services
{
    /// <summary>
    /// Writes the calendar as a styled, self-contained web page: one month grid per month in the
    /// range. This is the export that covers "I want to print my calendar" - the page carries a
    /// print stylesheet that flips to ink-friendly white, so Ctrl+P and Windows' print-to-PDF
    /// finish the job without Killendar owning a PDF layout engine.
    ///
    /// The page carries its own theme and accent switchers, KillerScan's report pattern
    /// (Export.cs there is the reference): all fifteen family palettes are embedded as CSS variable
    /// blocks, the page opens in whatever theme the app was in when it exported, and the reader's
    /// choice persists in localStorage. No network, no dependencies - the file stays a single
    /// self-contained page.
    ///
    /// The caller hands in ALREADY-EXPANDED events (EventStore.GetInRange), so repeats, series
    /// overrides and skipped dates all land on the right days without this file knowing repeats
    /// exist - same contract as the views.
    /// </summary>
    public static class HtmlExport
    {
        /// <summary>The key of the theme the host is wearing, "dark" when it has none.</summary>
        internal static Func<string> ThemeKey { get; set; } = () => "dark";

        /// <summary>The page's key for a theme and its accent. Bruised, Mourning, Delirium and Sepulchre have one for each of their colors,
        /// and the plain one is red in Bruised and Delirium, lavender in Mourning and teal in Sepulchre.</summary>
        internal static string KeyOf(string theme, string accent) =>
            theme is "98SE" or "SE98" ? "se98"
            : theme is "Bruised" or "Delirium" && accent != "Red" || theme == "Mourning" && accent != "Purple" || theme == "Sepulchre" && accent != "Teal" ? (theme + "-" + accent).ToLowerInvariant()
            : theme.ToLowerInvariant();

        public static void ExportToFile(List<CalendarEvent> events, DateTime from, DateTime toExclusive, string path,
                                        HtmlOptions? options = null)
        {
            FilePublication.WriteText(path, Build(events, from, toExclusive, options),
                                      new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        public static string Build(List<CalendarEvent> events, DateTime from, DateTime toExclusive, HtmlOptions? options = null)
        {
            options ??= new HtmlOptions();
            // All-day first, then by start, as the views show a day; every layout reads this order.
            events = [.. events.OrderBy(e => e.AllDay ? 0 : 1).ThenBy(e => e.Start)];
            var culture = CultureInfo.CurrentCulture;
            from        = from.Date;
            toExclusive = toExclusive == DateTime.MaxValue ? DateTime.MaxValue : toExclusive.Date;
            if (toExclusive <= from)
                toExclusive = from == DateTime.MaxValue.Date ? DateTime.MaxValue : from.AddDays(1);

            // Month/weekday names and week start all come from Windows' culture, the same way the
            // in-app views get them - so the page reads like the app on the machine it came from.
            DayOfWeek weekStart = WeekStartManager.FirstDay;

            var sb = new StringBuilder();
            string rangeLabel = DateFormatManager.Format(from) + " - "
                              + DateFormatManager.Format(toExclusive == DateTime.MaxValue
                                  ? toExclusive.Date : toExclusive.AddDays(-1));

            // Opens in the theme the app is wearing right now, so the page looks like the app
            // that made it; the switcher can take it anywhere from there.
            string current = ThemeKey();
            if (!Array.Exists(Themes, theme => theme.Key == current)) current = "dark";

            sb.Append("<!DOCTYPE html>\n<html lang=\"")
              .Append(Html(culture.TwoLetterISOLanguageName))
              .Append("\" class=\"theme-").Append(current)
              .Append("\">\n<head>\n<meta charset=\"utf-8\">\n<title>Killendar ")
              .Append(Html(rangeLabel))
              .Append("</title>\n<style>\n").Append(ThemeCss()).Append(Css)
              .Append("</style>\n</head>\n<body>\n");

            sb.Append("<header><div class=\"wm\">The <span>Killendar</span></div>")
              .Append("<div class=\"side\">")
              .Append("<div class=\"swrow\"><span class=\"swlabel\" id=\"themelabel\">Theme</span><div class=\"sw\" id=\"themesw\" role=\"group\" aria-labelledby=\"themelabel\"></div></div>")
              .Append("<div class=\"swrow\"><span class=\"swlabel\" id=\"accentlabel\">Accent</span><div class=\"sw\" id=\"accentsw\" role=\"group\" aria-labelledby=\"accentlabel\"></div></div>")
              .Append("<div class=\"range\">").Append(Html(rangeLabel)).Append("</div>")
              .Append("</div></header>\n");
            AppendLegend(sb, events);
            sb.Append("<main class=\"layout-").Append(options.Layout.ToString().ToLowerInvariant()).Append("\">\n");

            // A range far wider than what is in it (a typed end of 9999-12-31) would print every
            // empty day, week or month in between: millions of them. Past a year the pages run
            // from the first appointment to the last instead; the heading keeps the typed range.
            (from, toExclusive) = PageSpan(events, from, toExclusive);

            switch (options.Layout)
            {
                case HtmlLayout.Week:
                    AppendWeeks(sb, events, from, toExclusive, culture, weekStart, options);
                    break;
                case HtmlLayout.Day:
                case HtmlLayout.Agenda:
                    AppendDays(sb, events, from, toExclusive, culture, options);
                    break;
                default:
                    var monthStart = new DateTime(from.Year, from.Month, 1);
                    while (monthStart < toExclusive)
                    {
                        AppendMonth(sb, events, monthStart, from, toExclusive, culture, weekStart, options);
                        if (monthStart.Year == 9999 && monthStart.Month == 12) break;
                        monthStart = monthStart.AddMonths(1);
                    }
                    break;
            }

            sb.Append("</main>\n<footer>")
              .Append(Html(DateFormatManager.Format(DateTime.Today)))
              .Append(" - killendar.net</footer>\n<script>\n")
              .Append(SwitcherScript(current))
              .Append("</script>\n</body>\n</html>\n");

            return sb.ToString();
        }

        /// <summary>The colors of the categories the page uses, so a printed chip can be read.</summary>
        private static void AppendLegend(StringBuilder sb, List<CalendarEvent> events)
        {
            var names = events.SelectMany(e => EventStore.SplitCategories(e.Categories))
                              .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (names.Count == 0) return;
            sb.Append("<div class=\"legend\"><span class=\"swlabel\">")
              .Append(Html(UiText.Loc("Str_Html_Legend"))).Append("</span>");
            foreach (var name in names)
            {
                string hex = CategoryDefinitions.HexOf(name);
                if (!IsHex(hex)) hex = "#888888";
                sb.Append("<span class=\"cat\"><i style=\"background:").Append(hex).Append("\"></i>")
                  .Append(Html(name)).Append("</span>");
            }
            sb.Append("</div>\n");
        }

        /// <summary>A #RRGGBB color and nothing after it. \z, not $: $ also matches before a
        /// trailing newline, and "#AABBCC\n" from an edited .kcal then broke the whole export at
        /// Convert.ToInt32.</summary>
        internal static bool IsHex(string? hex) => Regex.IsMatch(hex ?? "", @"^#[0-9A-Fa-f]{6}\z");

        /// <summary>The appointment's first category color, for its bar or all-day fill, with
        /// whichever of white or near-black reads better on that fill. Nothing without one.</summary>
        internal static string CategoryStyle(CalendarEvent ev)
        {
            string? name = EventStore.SplitCategories(ev.Categories).FirstOrDefault();
            if (name == null) return "";
            string hex = CategoryDefinitions.HexOf(name);
            if (!IsHex(hex)) return "";
            static double Channel(int c) { double v = c / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
            int rgb = Convert.ToInt32(hex!.Substring(1), 16);
            double luma = 0.2126 * Channel(rgb >> 16) + 0.7152 * Channel((rgb >> 8) & 0xFF) + 0.0722 * Channel(rgb & 0xFF);
            double dark = Channel(0x11);   // #111: equal channels, so its luminance is one channel's
            string text = 1.05 / (luma + 0.05) >= (luma + 0.05) / (dark + 0.05) ? "#fff" : "#111";
            return " style=\"--cat:" + hex + ";--cat-text:" + text + "\"";
        }

        internal static (DateTime From, DateTime ToExclusive) PageSpan(List<CalendarEvent> events, DateTime from, DateTime toExclusive)
        {
            if (toExclusive != DateTime.MaxValue && (toExclusive - from).TotalDays <= 366) return (from, toExclusive);
            if (events.Count == 0) return (from, from == DateTime.MaxValue.Date ? DateTime.MaxValue : from.AddDays(1));
            var first = events.Min(e => e.Start.Date);
            var last = events.Max(e => e.AllDay ? CalendarDateSpan.VisibleAllDayEnd(e.Start, e.End).Date : e.End.Date);
            var pageFrom = first > from ? first : from;
            var pageTo = last >= DateTime.MaxValue.Date ? DateTime.MaxValue : last.AddDays(1);
            return (pageFrom, pageTo < toExclusive ? pageTo : toExclusive);
        }

        /// <summary>One table per week, seven days across, each day listing its appointments with
        /// times and the chosen details. A week list rather than an hour grid: it fits a page.</summary>
        private static void AppendWeeks(StringBuilder sb, List<CalendarEvent> events, DateTime from, DateTime toExclusive,
                                        CultureInfo culture, DayOfWeek weekStart, HtmlOptions options)
        {
            int back = ((int)from.DayOfWeek - (int)weekStart + 7) % 7;
            // The first week of the calendar's range cannot step back before the year 1.
            var week = (from - DateTime.MinValue).TotalDays >= back ? from.AddDays(-back) : from;
            while (week < toExclusive)
            {
                sb.Append("<section class=\"week\">\n<h2>")
                  .Append(Html(string.Format(UiText.Loc("Str_Html_WeekOf"), DateFormatManager.Format(week))))
                  .Append("</h2>\n<table>\n<thead><tr>");
                for (int i = 0; i < 7; i++)
                {
                    var d = week.AddDays(i);
                    sb.Append("<th>").Append(Html(culture.DateTimeFormat.AbbreviatedDayNames[(int)d.DayOfWeek]))
                      .Append(' ').Append(d.Day).Append("</th>");
                }
                sb.Append("</tr></thead>\n<tbody><tr>");
                for (int i = 0; i < 7; i++)
                {
                    var d = week.AddDays(i);
                    bool inRange = d >= from && d < toExclusive;
                    sb.Append(inRange ? "<td>" : "<td class=\"off\">");
                    if (inRange) foreach (var ev in events.Where(e => e.OccursOn(d))) AppendEntry(sb, ev, d, culture, options);
                    sb.Append("</td>");
                }
                sb.Append("</tr></tbody>\n</table>\n</section>\n");
                if (week > DateTime.MaxValue.AddDays(-8)) break;
                week = week.AddDays(7);
            }
        }

        /// <summary>Day: every day of the range, empty ones saying so. Agenda: only the days that
        /// have something.</summary>
        private static void AppendDays(StringBuilder sb, List<CalendarEvent> events, DateTime from, DateTime toExclusive,
                                       CultureInfo culture, HtmlOptions options)
        {
            for (var d = from; d < toExclusive; d = d.AddDays(1))
            {
                var onDay = events.Where(e => e.OccursOn(d)).OrderBy(e => e.AllDay ? 0 : 1).ThenBy(e => e.Start).ToList();
                if (onDay.Count == 0 && options.Layout == HtmlLayout.Agenda) { if (d.Date == DateTime.MaxValue.Date) break; continue; }
                sb.Append("<section class=\"day\">\n<h2>").Append(Html(d.ToString("D", culture))).Append("</h2>\n");
                if (onDay.Count == 0)
                    sb.Append("<div class=\"det\">").Append(Html(UiText.Loc("Str_Side_NoAppointments"))).Append("</div>");
                foreach (var ev in onDay) AppendEntry(sb, ev, d, culture, options);
                sb.Append("</section>\n");
                if (d.Date == DateTime.MaxValue.Date) break;
            }
        }

        /// <summary>One appointment with its time, title and the details the options allow.</summary>
        private static void AppendEntry(StringBuilder sb, CalendarEvent ev, DateTime day, CultureInfo culture, HtmlOptions options)
        {
            string cls = ev.AllDay ? "ev allday" : ev.Start.Date == day.Date ? "ev" : "ev cont";
            sb.Append("<div class=\"").Append(cls).Append('"').Append(cls == "ev cont" ? "" : CategoryStyle(ev)).Append('>');
            if (!ev.AllDay && ev.Start.Date == day.Date)
                sb.Append("<span class=\"tm\">").Append(Html(DateFormatManager.Time(ev.Start, culture))).Append(" - ")
                  .Append(Html(DateFormatManager.Time(ev.End, culture))).Append("</span> ");
            sb.Append(Html(TitleOf(ev)));
            AppendDetails(sb, ev, options);
            sb.Append("</div>");
        }

        private static void AppendDetails(StringBuilder sb, CalendarEvent ev, HtmlOptions options)
        {
            if (options.Locations && !string.IsNullOrWhiteSpace(ev.Location))
                sb.Append("<div class=\"det\">").Append(Html(ev.Location)).Append("</div>");
            if (options.Descriptions && !string.IsNullOrWhiteSpace(ev.Description))
                sb.Append("<div class=\"det\">").Append(Html(ev.Description).Replace("\n", "<br>")).Append("</div>");
            if (options.Attendees && ev.Attendees.Count > 0)
                sb.Append("<div class=\"det\">").Append(Html(string.Join(", ", ev.Attendees))).Append("</div>");
        }

        private static void AppendMonth(StringBuilder sb, List<CalendarEvent> events,
                                        DateTime monthStart, DateTime from, DateTime toExclusive,
                                        CultureInfo culture, DayOfWeek weekStart, HtmlOptions options)
        {
            sb.Append("<section class=\"month\">\n<h2>")
              .Append(Html(monthStart.ToString("MMMM yyyy", culture)))
              .Append("</h2>\n<table>\n<thead><tr>");

            for (int i = 0; i < 7; i++)
            {
                var d = (DayOfWeek)(((int)weekStart + i) % 7);
                sb.Append("<th>").Append(Html(culture.DateTimeFormat.AbbreviatedDayNames[(int)d])).Append("</th>");
            }
            sb.Append("</tr></thead>\n<tbody>\n");

            long firstDay = monthStart.Ticks / TimeSpan.TicksPerDay;
            long lastDay = firstDay + DateTime.DaysInMonth(monthStart.Year, monthStart.Month) - 1;
            int shift = ((int)monthStart.DayOfWeek - (int)weekStart + 7) % 7;
            long day = firstDay - shift;
            while (day <= lastDay)
            {
                sb.Append("<tr>");
                for (int i = 0; i < 7; i++, day++)
                {
                    if (day < firstDay || day > lastDay)
                    {
                        // Out-of-month cells stay empty rather than showing the neighbor month's
                        // appointments again - on paper a duplicate reads as a second appointment.
                        sb.Append("<td class=\"out\"></td>");
                        continue;
                    }

                    var cell = new DateTime(day * TimeSpan.TicksPerDay);
                    bool inRange = cell >= from && cell < toExclusive;
                    sb.Append(inRange ? "<td>" : "<td class=\"off\">");
                    sb.Append("<div class=\"dn\">").Append(cell.Day).Append("</div>");

                    if (inRange)
                    {
                        foreach (var ev in events)
                        {
                            if (!ev.OccursOn(cell)) continue;

                            if (ev.AllDay)
                            {
                                sb.Append("<div class=\"ev allday\"").Append(CategoryStyle(ev)).Append('>')
                                  .Append(Html(TitleOf(ev)));
                                AppendDetails(sb, ev, options);
                                sb.Append("</div>");
                            }
                            else if (ev.Start.Date == cell.Date)
                            {
                                sb.Append("<div class=\"ev\"").Append(CategoryStyle(ev)).Append("><span class=\"tm\">")
                                  .Append(Html(DateFormatManager.Time(ev.Start, culture)))
                                  .Append("</span> ").Append(Html(TitleOf(ev)));
                                AppendDetails(sb, ev, options);
                                sb.Append("</div>");
                            }
                            else
                            {
                                // A later day of a multi-day appointment: title only, dimmed
                                // time slot, so the span is visible without restating the clock.
                                sb.Append("<div class=\"ev cont\">")
                                  .Append(Html(TitleOf(ev))).Append("</div>");
                            }
                        }
                    }

                    sb.Append("</td>");
                }
                sb.Append("</tr>\n");
            }

            sb.Append("</tbody>\n</table>\n</section>\n");
        }

        private static string TitleOf(CalendarEvent ev)
            => string.IsNullOrWhiteSpace(ev.Title) ? UiText.Loc("Str_Cal_NoTitle") : ev.Title;

        private static string Html(string s) => WebUtility.HtmlEncode(s ?? "");

        // Family palettes, embedded as CSS variable blocks.
        // Neutral hexes from KillerScan's report table (the family's shared values); the three
        // neutral families carry Killendar's OWN reds - Dark #DD504B, Light #931A1A, Black
        // #FF2929 - because each neutral family defines its own red and Killendar's branding
        // keys off Dark's (ThemeManager.cs has the full story).
        private readonly struct ReportTheme(string key, string bg, string surface, string accent,
                                            string text, string muted, string dim, string border, string outCell)
        {
            public readonly string Key = key, Bg = bg, Surface = surface, Accent = accent,
                                   Text = text, Muted = muted, Dim = dim, Border = border, Out = outCell;
        }

        // Mourning has a color on the window and a dark calendar in it, so its words and accent come twice: for the page around
        // the calendar, and for the days and appointments. The plain one is lavender.
        private readonly struct MourningColor(ReportTheme window, string head, string headText, string pane, string card,
                                              string accent, string muted, string line)
        {
            public readonly ReportTheme Window = window;
            public readonly string Head = head, HeadText = headText, Pane = pane, Card = card, Accent = accent, Muted = muted, Line = line;
        }

        private static readonly MourningColor[] Mourning =
        [
            Light("red",     "#d197a1", "#d1a5ac", "#003e3e", "#2a181b", "#372427", "#a3777e", "#5e5455", "#463f40", "#b0f2f2", "#f8eff0", "#8c656c"),
            Light("orange",  "#dba682", "#dbb398", "#004365", "#291a10", "#36261c", "#ad8468", "#5d544f", "#463f3b", "#b2dffe", "#f7f0ec", "#886955"),
            Light("yellow",  "#dbcd88", "#e1d7a4", "#663f8b", "#221e0d", "#2e2a19", "#b2a772", "#58564e", "#42403a", "#dcc0fb", "#f3f2ea", "#77704f"),
            Light("green",   "#9cb999", "#abc0a8", "#642560", "#162214", "#222e20", "#7c9279", "#525851", "#3e423d", "#f7bbf0", "#eef4ed", "#5e765b"),
            Light("teal",    "#99cec2", "#add4cb", "#842f28", "#0c231f", "#182f2b", "#7da59c", "#4e5856", "#3a4240", "#fdb8b0", "#ebf4f2", "#4c776f"),
            Light("blue",    "#9ec5e1", "#b0cde3", "#802848", "#10202b", "#1c2c38", "#809eb4", "#50575d", "#3c4146", "#ffb9cf", "#ecf3f8", "#54738a"),
            new(new("mourning", "#69607c", "#574e69", "#ffddd2", "#ffffff", "#f3f0f8", "#f3f0f8", "#7e7494", "#69607c"),
                "#aea3c3", "#211c2b", "#5f5c66", "#47454c", "#ffb199", "#f3f0f8", "#7e7494"),
            Light("magenta", "#c89ec3", "#cbacc8", "#004424", "#261925", "#332531", "#9d7d99", "#5c545b", "#453f44", "#aef5c6", "#f6eff5", "#836780"),
        ];

        // A light window's headings have its own color and words.
        private static MourningColor Light(string color, string window, string menu, string accent, string text, string muted, string line,
                                           string pane, string card, string paneAccent, string paneMuted, string paneLine) =>
            new(new("mourning-" + color, window, menu, accent, text, muted, muted, line, window), window, text, pane, card, paneAccent, paneMuted, paneLine);

        private static readonly ReportTheme[] Themes =
        [
            new("dark",     "#1c1c1c", "#333333", "#DD504B", "#e0e0e0", "#a0a0a0", "#6a6a6a", "#2e2e2e", "#191919"),
            new("light",    "#dcdcdc", "#f0f0f0", "#931A1A", "#1a1a1a", "#555555", "#8a8a8a", "#b0b0b0", "#d2d2d2"),
            new("black",    "#000000", "#0d0d0d", "#FF2929", "#ffffff", "#cccccc", "#8a8a8a", "#2a2a2a", "#0a0a0a"),
            // In Bruised the color is the whole page's, so each has a palette. The plain one is red.
            new("bruised",         "#240c0d", "#2c1012", "#e8485a", "#fffde8", "#f8c99e", "#c99f83", "#401d1d", "#1d090a"),
            new("bruised-orange",  "#310e00", "#421600", "#f7873f", "#fffde8", "#f8c99e", "#c99f83", "#662907", "#270b00"),
            new("bruised-yellow",  "#211a00", "#2e2500", "#f3d83f", "#fffde8", "#f0dc78", "#b4a55a", "#4b3d00", "#1a1500"),
            new("bruised-green",   "#002115", "#002e1c", "#3fbf6f", "#fffde8", "#e0d49a", "#a89f74", "#0f4a30", "#001a10"),
            new("bruised-teal",    "#001e1f", "#002a2c", "#35baba", "#fffde8", "#e0d49a", "#a89f74", "#004144", "#001819"),
            new("bruised-blue",    "#001a28", "#00263a", "#3aa0d8", "#fffde8", "#e0d49a", "#a89f74", "#183450", "#001420"),
            new("bruised-purple",  "#200f31", "#2d1744", "#b267f5", "#fffde8", "#e0d49a", "#a89f74", "#442861", "#1a0c27"),
            new("bruised-magenta", "#2d091f", "#3e0f2c", "#ed58a9", "#fffde8", "#f8c99e", "#c99f83", "#5a1f43", "#240719"),
            new("se98", "#c0c0c0", "#c0c0c0", "#004f00", "#000000", "#404040", "#4f4f4f", "#808080", "#ffffff"),
            // Trash Polka: Dark's neutrals on an ink-black window with its red accent. The tattoo
            // ink is an app-only paint and is not part of the export.
            new("trashpolka", "#000000", "#333333", "#D7263D", "#e0e0e0", "#a3a3a3", "#858585", "#2e2e2e", "#161616"),
            // Exposure without its film, which is an app-only paint as well.
            new("exposure", "#150D0A", "#261812", "#F26727", "#F6EAD8", "#C9B698", "#A08F76", "#42291F", "#100907"),
            new("decay", "linear-gradient(90deg,#3b3f46 0%,#50564b 100%)", "#514e48", "#d1c8aa", "#f2f4f3", "#d8cfb5", "#cdc7bd", "#6b705c", "#403f3b"),
            .. Mourning.Select(color => color.Window),
            // In Sepulchre the color is in the page's fade and the accent. The plain one is teal.
            Sepulchre("sepulchre-red", "#713a39", "#fea9a5"),
            Sepulchre("sepulchre-orange", "#783900", "#ffac76"),
            Sepulchre("sepulchre-yellow", "#5f4900", "#efd55f"),
            Sepulchre("sepulchre-green", "#355538", "#97cd9c"),
            Sepulchre("sepulchre", "#2c5458", "#8ccac8"),
            Sepulchre("sepulchre-blue", "#334e71", "#9bc2f6"),
            Sepulchre("sepulchre-purple", "#53436e", "#cbb5f5"),
            Sepulchre("sepulchre-magenta", "#683c56", "#f3a9d3"),
            // In Delirium each color is a pair, with a calendar and an accent of its own. The plain one is red.
            Delirium("delirium", "#641d25", "#2f2853", "#3e3c50", "#f29200", "#b4b6b1", "#8e101c", "#343344"),
            Delirium("delirium-orange", "#6e3a0c", "#182c52", "#343e50", "#35d3c6", "#c0c2bd", "#844917", "#2b3546"),
            Delirium("delirium-yellow", "#73510a", "#47234f", "#443b4a", "#8ccdff", "#cbcdc8", "#886114", "#3b3241"),
            Delirium("delirium-green", "#0e4b31", "#522d16", "#35433d", "#ff8269", "#c7c9c4", "#1a5d3f", "#2c3a34"),
            new("delirium-teal", "linear-gradient(90deg,#563343 0%,#365b58 100%)", "#3f4947", "#ffb199", "#f2f4f3", "#d8cfb5", "#cec8bd", "#4a5154", "#232a2b"),
            Delirium("delirium-blue", "#17326f", "#561430", "#41384f", "#ff93c4", "#babcb7", "#224287", "#382f45"),
            Delirium("delirium-purple", "#5e1764", "#004a4c", "#314548", "#ead900", "#d4d6d1", "#109fa3", "#293c3f"),
            Delirium("delirium-magenta", "#6e144c", "#40430f", "#404335", "#c6f135", "#cdcfca", "#85215e", "#373a2c"),
        ];

        private static ReportTheme Delirium(string key, string from, string to, string surface, string accent, string dim, string border, string outside) =>
            new(key, "linear-gradient(90deg," + from + " 0%," + to + " 100%)", surface, accent, "#f4f4f0", "#d7d7cf", dim, border, outside);

        private static ReportTheme Sepulchre(string key, string fade, string accent) =>
            new(key, "linear-gradient(90deg,#25282b 0%," + fade + " 100%)", "#454039", accent, "#f4f4f0", "#d7d7cf", "#bdbfba", "#835a30", "#3a352f");

        /// <summary>One html.theme-X variable block per palette, built without interpolation so
        /// the braces stay readable (KillerScan's approach, for KillerScan's reason).</summary>
        private static string ThemeCss()
        {
            var b = new StringBuilder();
            foreach (var t in Themes)
                b.Append("html.theme-").Append(t.Key).Append('{')
                 .Append("--bg:").Append(t.Bg).Append(';')
                 .Append("--surface:").Append(t.Surface).Append(';')
                 .Append("--accent:").Append(t.Accent).Append(';')
                 .Append("--text:").Append(t.Text).Append(';')
                 .Append("--muted:").Append(t.Muted).Append(';')
                 .Append("--dim:").Append(t.Dim).Append(';')
                 .Append("--border:").Append(t.Border).Append(';')
                 .Append("--out:").Append(t.Out).Append(";}\n");
            // Only on screen. Paper is white, and the window's dark accent is the one that prints well.
            b.Append("@media screen {\n");
            foreach (var m in Mourning)
            {
                string on = "html.theme-" + m.Window.Key + " ";
                b.Append(on).Append("td:not(.out),").Append(on).Append(".day>.ev{--pane:").Append(m.Pane).Append(";--surface:").Append(m.Card)
                 .Append(";--accent:").Append(m.Accent).Append(";--text:#ffffff;--muted:").Append(m.Muted).Append(";--dim:").Append(m.Muted)
                 .Append(";--border:").Append(m.Line).Append(";color:var(--text);}\n")
                 .Append(on).Append("td:not(.out){background:var(--pane);}\n")
                 .Append(on).Append("td,").Append(on).Append("th{border-color:var(--border);}\n")
                 .Append(on).Append("th{background:").Append(m.Head).Append(";color:").Append(m.HeadText).Append(";}\n");
            }
            b.Append("}\n");
            return b.ToString();
        }

        /// <summary>
        /// The switcher rows: theme circles and accent circles, KillerScan's script adapted
        /// (kdTheme / kdAccent keys). The reader's picks persist in localStorage and win over
        /// the exported default on the next open.
        /// </summary>
        private static string SwitcherScript(string current)
        {
            var b = new StringBuilder();
            b.Append("var DEFAULT_THEME='").Append(current).AppendLine("';");
            // The buttons' tooltips: the app's own names in its language, or the English ones where the host has none.
            static string Name(string key, string english) => (UiText.Lookup(key) ?? english).Replace("\\", "\\\\").Replace("'", "\\'").Replace("<", "\\x3C");
            string Theme(string id, string english, string color) => $"['{id}','{Name("Str_Theme_" + english.Replace(" ", ""), english)}','{color}']";
            string Accent(string color, string english) => $"['{color}','{Name("Str_Color_" + english, english)}']";
            b.Append("var THEMES=[").Append(string.Join(",", Theme("dark", "Dark", "#3a3a3a"), Theme("light", "Light", "#e8e8e8"),
                Theme("black", "Black", "#000000"), Theme("se98", "98SE", "#c0c0c0"), Theme("trashpolka", "Trash Polka", "#121212"), Theme("exposure", "Exposure", "#42291F"),
                Theme("bruised", "Bruised", "#4a1f20"), Theme("mourning", "Mourning", "#69607c"), Theme("delirium", "Delirium", "#3e3c50"),
                Theme("sepulchre", "Sepulchre", "#454039"), Theme("decay", "Decay", "#514e48"))).AppendLine("];");
            (string Color, string Name)[] accents = [("#DD504B", "Red"), ("#E8962C", "Orange"), ("#EAD900", "Yellow"), ("#1ea54c", "Green"),
                ("#1FB8A8", "Teal"), ("#50AEE8", "Blue"), ("#B982E3", "Purple"), ("#FF6CD1", "Magenta")];
            // The themes whose color is the page's: what a click on each color opens.
            string Own(string theme) => theme.ToLowerInvariant() + ":{" + string.Join(",", accents.Select(a => $"'{a.Color}':'{KeyOf(theme, a.Name)}'")) + "}";
            b.Append("var OWN={").Append(Own("Bruised")).Append(',').Append(Own("Mourning")).Append(',').Append(Own("Delirium")).Append(',').Append(Own("Sepulchre")).AppendLine("};");
            b.AppendLine("var OLD={blood:'bruised',greed:'bruised-green',cyanotic:'bruised-blue',malaise:'delirium-teal',ectoplasm:'delirium-purple'};");   // what a reader saved in an older page
            b.AppendLine("function ownColor(t){for(var f in OWN)for(var c in OWN[f])if(OWN[f][c]===t)return {theme:f,color:c};return null}");
            // The color each of them had last, which its button opens.
            b.AppendLine("var theme=DEFAULT_THEME,accent=null,last={bruised:'bruised',mourning:'mourning',delirium:'delirium',sepulchre:'sepulchre'},first=ownColor(DEFAULT_THEME);if(first)last[first.theme]=DEFAULT_THEME;");
            b.AppendLine("var sw=document.getElementById('themesw'),asw=document.getElementById('accentsw');");
            b.AppendLine("function mark(k,name,value){for(var i=0;i<k.length;i++){var active=k[i].getAttribute(name)===value;k[i].className=active?'active':'';k[i].setAttribute('aria-pressed',String(active));}}");
            // Such a theme has its own color, and the accent picked for the other themes waits.
            b.AppendLine("function showAccent(){var own=ownColor(theme),s=document.documentElement.style;if(accent&&!own)s.setProperty('--accent',accent);else s.removeProperty('--accent');mark(asw.children,'data-c',own?own.color:accent);}");
            b.AppendLine("function setTheme(t){t=OLD[t]||t;if(!ownColor(t)&&!THEMES.some(function(a){return a[0]===t}))t=DEFAULT_THEME;theme=t;var own=ownColor(t);if(own)last[own.theme]=t;document.documentElement.className='theme-'+t;try{localStorage.setItem('kdTheme',t)}catch(e){}mark(sw.children,'data-t',own?own.theme:t);showAccent();}");
            b.AppendLine("THEMES.forEach(function(a){var x=document.createElement('button');x.type='button';x.title=a[1];x.setAttribute('aria-label',a[1]);x.setAttribute('aria-pressed','false');x.setAttribute('data-t',a[0]);x.style.background=a[2];x.onclick=function(){setTheme(last[a[0]]||a[0])};sw.appendChild(x);});");
            b.AppendLine("var saved=null;try{saved=localStorage.getItem('kdTheme')}catch(e){}");
            b.AppendLine("setTheme(saved);");
            b.Append("var ACCENTS=[").Append(string.Join(",", accents.Select(a => Accent(a.Color, a.Name)))).AppendLine("];");
            b.AppendLine("function setAccent(c){if(!ACCENTS.some(function(a){return a[0]===c}))c=null;accent=c;try{if(c)localStorage.setItem('kdAccent',c);else localStorage.removeItem('kdAccent')}catch(e){}showAccent();}");
            b.AppendLine("ACCENTS.forEach(function(a){var x=document.createElement('button');x.type='button';x.title=a[1];x.setAttribute('aria-label',a[1]);x.setAttribute('aria-pressed','false');x.setAttribute('data-c',a[0]);x.style.background=a[0];x.onclick=function(){var own=ownColor(theme);if(own)setTheme(OWN[own.theme][a[0]]);else setAccent(a[0])};asw.appendChild(x);});");
            b.AppendLine("var savedA=null;try{savedA=localStorage.getItem('kdAccent')}catch(e){}");
            b.AppendLine("setAccent(savedA);");
            return b.ToString();
        }

        // Everything colored reads from the variables, so the switcher repaints the whole page.
        // Print stays FIXED light regardless of the on-screen theme - a fridge copy should not
        // cost a cartridge because the reader happened to be on Black.
        private const string Css = @"
* { box-sizing: border-box; margin: 0; padding: 0; }
body { background: var(--bg); color: var(--text); font-family: 'Segoe UI', sans-serif; padding: 28px; }
header { display: flex; align-items: flex-start; justify-content: space-between; margin-bottom: 22px; }
.wm { font-size: 24px; }
.wm span { color: var(--accent); font-weight: bold; font-size: 30px; }
.side { display: flex; flex-direction: column; gap: 6px; align-items: flex-end; }
.swrow { display: flex; align-items: center; gap: 8px; }
.swlabel { color: var(--muted); font-size: 10px; font-family: Consolas, monospace;
           letter-spacing: .5px; text-transform: uppercase; }
.sw { display: flex; gap: 7px; align-items: center; }
.sw button { width: 18px; height: 18px; border-radius: 50%; border: 2px solid var(--border);
             cursor: pointer; padding: 0; outline: none; transition: transform .1s; }
.sw button:hover { transform: scale(1.15); }
.sw button:focus-visible { outline: 2px solid var(--text); outline-offset: 3px; }
.sw button.active { border-color: var(--text); }
.range { color: var(--muted); font-family: Consolas, monospace; font-size: 13px; }
.month, .week { margin-bottom: 30px; }
.month h2, .week h2, .day h2 { font-size: 18px; font-weight: 600; margin-bottom: 8px; }
.day { margin-bottom: 18px; }
.layout-week td { height: 120px; padding-bottom: 10px; }
.det { color: var(--muted); font-size: 10.5px; line-height: 1.35; }
.legend { display: flex; flex-wrap: wrap; gap: 6px 14px; align-items: center; margin: -10px 0 18px; font-size: 12px; }
.legend .cat { display: inline-flex; align-items: center; gap: 6px; }
.legend i { display: inline-block; width: 11px; height: 11px; border-radius: 2px; }
table { width: 100%; border-collapse: collapse; table-layout: fixed; }
th { background: var(--surface); color: var(--muted); font-family: Consolas, monospace; font-size: 11px;
     font-weight: normal; text-transform: uppercase; padding: 5px 6px; text-align: left;
     border: 1px solid var(--border); }
td { border: 1px solid var(--border); vertical-align: top; padding: 4px 5px 6px;
     height: 84px; overflow: hidden; }
td.out { background: var(--out); }
td.off .dn { color: var(--border); }
.dn { font-family: Consolas, monospace; font-size: 12px; color: var(--dim); margin-bottom: 3px; }
.ev { font-size: 11.5px; line-height: 1.35; margin-bottom: 2px; border-left: 2px solid var(--cat, var(--accent));
      padding-left: 5px; word-wrap: break-word; }
.ev.allday { background: var(--cat, var(--accent)); color: var(--cat-text, #fff); border-left: none; border-radius: 2px;
             padding: 1px 5px; }
.ev.cont { border-left-color: var(--dim); color: var(--muted); }
.tm { font-family: Consolas, monospace; color: var(--muted); font-size: 10.5px; }
footer { color: var(--dim); font-family: Consolas, monospace; font-size: 11px; margin-top: 10px; }
@media screen {
  th { background: color-mix(in srgb, var(--accent) 22%, var(--surface)); color: var(--text);
       box-shadow: inset 0 -2px 0 var(--accent); }
  th, td { border-color: color-mix(in srgb, var(--accent) 35%, var(--border)); }
  .dn { color: var(--text); color: color-mix(in srgb, var(--accent) 30%, var(--text)); font-weight: 600; }
  .ev { background: var(--surface); background: color-mix(in srgb, var(--accent) 16%, var(--surface)); }
  .ev.allday { background: var(--surface); background: color-mix(in srgb, var(--accent) 24%, var(--surface));
               color: var(--text); box-shadow: inset 0 0 0 1px var(--cat, var(--accent)); }
  .ev.cont, .tm { color: var(--text); }
}
@media print {
  body { background: #fff; color: #111; }
  .sw, .swrow { display: none; }
  th { background: #eee; color: #555; border-color: #bbb; }
  td { border-color: #bbb; }
  td.out { background: #f6f6f6; }
  .dn { color: #888; }
  .ev.cont { color: #666; border-left-color: #999; }
  .tm { color: #555; }
  .range, footer { color: #777; }
  /* A whole month or week rarely fits one page; asked not to split, the browser moved it to
     the next page and split it there, leaving the first page empty. Rows, days and single
     appointments stay whole instead, each month starts a page, and headings repeat. */
  tr, .day, .ev { break-inside: avoid; page-break-inside: avoid; }
  thead { display: table-header-group; }
  .month + .month { break-before: page; page-break-before: always; }
  h2 { break-after: avoid; page-break-after: avoid; }
  .det { color: #555; }
  .legend i, .ev { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
}
";
    }
}

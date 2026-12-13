using System;

namespace Killendar.Services
{
    /// <summary>How the web page lays the range out.</summary>
    public enum HtmlLayout { Month, Week, Day, Agenda }

    /// <summary>
    /// The web page's layout and which private details it carries. Locations are on by default,
    /// descriptions and attendees off: a printed page leaves the desk, and notes and other
    /// people's addresses should only go with it when someone chose that. Remembered as one
    /// setting ("HtmlExport").
    /// </summary>
    public sealed class HtmlOptions
    {
        public const string Setting = "HtmlExport";
        public HtmlLayout Layout { get; set; } = HtmlLayout.Month;
        public bool Locations { get; set; } = true;
        public bool Descriptions { get; set; }
        public bool Attendees { get; set; }

        public string ToSetting() =>
            Layout + ";" + (Locations ? "L" : "") + (Descriptions ? "D" : "") + (Attendees ? "A" : "");

        public static HtmlOptions Parse(string? setting)
        {
            var options = new HtmlOptions();
            if (string.IsNullOrEmpty(setting)) return options;
            var parts = setting!.Split(';');
            if (Enum.TryParse<HtmlLayout>(parts[0], out var layout) && Enum.IsDefined(typeof(HtmlLayout), layout))
                options.Layout = layout;
            if (parts.Length > 1)
            {
                options.Locations = parts[1].Contains('L');
                options.Descriptions = parts[1].Contains('D');
                options.Attendees = parts[1].Contains('A');
            }
            return options;
        }
    }
}

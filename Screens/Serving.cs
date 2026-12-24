using System.Globalization;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>What the engine asks of the app it is in. The Windows app does the same when it starts. A phone needs it without a
    /// window too, when it plans reminders.</summary>
    internal static class Serving
    {
        internal static void Start(Func<Words> words, Host host)
        {
            UiText.Lookup = name => words().Find(name);
            SetCulture(words(), host);
            DateFormatManager.GetSetting = Settings.Get;
            DateFormatManager.SetSetting = Settings.Set;
            DateFormatManager.InterfaceIsRightToLeft = () => words().IsRightToLeft;
            DateFormatManager.Initialize();
            WeekStartManager.GetSetting = Settings.Get;
            WeekStartManager.SetSetting = Settings.Set;
            WorkSchedule.Load(Settings.Get(WorkSchedule.DaysSetting), Settings.Get(WorkSchedule.HoursSetting));
        }

        /// <summary>Months and weekdays are written in the language of the app. The phone's own region
        /// counts as long as it speaks that language.</summary>
        internal static void SetCulture(Words words, Host host)
        {
            var own = CultureInfo.GetCultureInfo(words.Tag);
            var culture = (CultureInfo)(host.Region.TwoLetterISOLanguageName == own.TwoLetterISOLanguageName ? host.Region : own).Clone();
            // The calendar that is drawn is the Gregorian one, so its names have to be too.
            if (culture.DateTimeFormat.Calendar is not GregorianCalendar && culture.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault() is { } gregorian)
            {
                culture.DateTimeFormat.Calendar = gregorian;
                // With it .NET takes patterns that put the year first. These languages write the day first.
                (culture.DateTimeFormat.LongDatePattern, culture.DateTimeFormat.YearMonthPattern) = ("dddd d MMMM yyyy", "MMMM yyyy");
            }
            if (host.Uses24Hours is { } whole) culture.DateTimeFormat.ShortTimePattern = whole ? "HH:mm" : "h:mm tt";
            if (string.IsNullOrWhiteSpace(culture.DateTimeFormat.AMDesignator)) (culture.DateTimeFormat.AMDesignator, culture.DateTimeFormat.PMDesignator) = ("AM", "PM");
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
            WeekStartManager.Initialize(culture.DateTimeFormat.FirstDayOfWeek);
        }
    }
}

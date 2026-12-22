using System;

namespace Killendar.Services
{
    /// <summary>
    /// String lookup for engine code. The host owns the translations and plugs its lookup in here.
    /// A missing string, or a host without any, shows the key itself, so a gap is visible instead
    /// of blank.
    /// </summary>
    internal static class UiText
    {
        /// <summary>The host's translations: the text for a Str_ key, or null when it has none.</summary>
        internal static Func<string, string?> Lookup { get; set; } = _ => null;

        internal static string Loc(string key) => Lookup(key) ?? key;

        /// <summary>A message without a period, and a whole sentence after it. The message gets the period its language uses,
        /// which is the one the sentence ends with, unless it already ends with a mark, as a title like "Lunch?" does.</summary>
        internal static string ThenSentence(string message, string sentence)
        {
            const string Periods = ".。।۔", Ends = Periods + "!?…！？؟";
            char period = sentence.Length > 0 ? sentence[sentence.Length - 1] : ' ';
            if (message.Length > 0 && Ends.IndexOf(message[message.Length - 1]) < 0 && Periods.IndexOf(period) >= 0) message += period;
            // Chinese and Japanese have no space between sentences. Their period brings its own.
            return message.EndsWith("。", StringComparison.Ordinal) ? message + sentence : message + " " + sentence;
        }
    }
}

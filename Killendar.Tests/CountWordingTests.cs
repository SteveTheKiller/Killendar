using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>A line with a count has to read right at one ("Imported 1 appointments" did not).
    /// In languages whose words change with the number, the count stands on its own after a colon
    /// or in parentheses instead of in front of a noun or a verb.</summary>
    public sealed class CountWordingTests
    {
        private static readonly string[] Keys =
        [
            "Str_Status_Imported", "Str_Status_ImportedSkipped", "Str_Status_ImportRepeat", "Str_Status_ImportZone",
            "Str_Status_ImportUnreadable", "Str_Status_ImportUnsupported", "Str_Status_ImportUnsupportedRanges",
            "Str_Status_ImportCanceled", "Str_Status_ImportMalformed", "Str_Status_ImportNewer", "Str_Status_ImportCancelsHere",
            "Str_Imp_Saving", "Str_Imp_Applying", "Str_Imp_PreviewHead", "Str_Status_Exported", "Str_Status_ExportZoneUtc",
            "Str_Status_Migrated", "Str_Rem_Locked", "Str_Rem_DueCount",
            "Str_Sync_OfflineWaits", "Str_Sync_ToSend", "Str_Sync_ToShow", "Str_Sync_FilesToSend", "Str_Sync_FilesToLoad", "Str_Sync_Locked",
            "Str_Sync_Vanished", "Str_Sync_VanishedBy", "Str_Sync_CardItems", "Str_Sync_Same", "Str_Sync_OnlyHere", "Str_Sync_OnlyThere", "Str_Sync_Different",
        ];

        [Theory]
        [InlineData("en-US")]
        [InlineData("de-DE")]
        [InlineData("es")]
        [InlineData("fr-FR")]
        [InlineData("it-IT")]
        [InlineData("nb-NO")]
        [InlineData("pt-BR")]
        [InlineData("sv-SE")]
        [InlineData("he-IL")]
        [InlineData("ar")]
        [InlineData("hi-IN")]
        [InlineData("ur-PK")]
        [InlineData("cs-CZ")]
        [InlineData("pl-PL")]
        [InlineData("ru-RU")]
        [InlineData("uk-UA")]
        [InlineData("sl-SI")]
        public void ACountNeverLeadsTheWordsItWouldHaveToAgreeWith(string locale)
        {
            var root = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "Killendar.csproj"))) root = root.Parent;
            string path = Path.Combine(root!.FullName, "Strings", locale + ".xaml");
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            Dictionary<string, string> strings = XDocument.Load(path).Root!.Elements()
                .Where(e => e.Attribute(x + "Key") != null)
                .ToDictionary(e => e.Attribute(x + "Key")!.Value, e => e.Value);
            var wrong = Keys.Where(key => Regex.IsMatch(strings[key], @"\{[01]\}\s+\p{L}"))
                .Select(key => key + ": " + strings[key]).ToArray();
            Assert.True(wrong.Length == 0, string.Join(Environment.NewLine, wrong));
        }
    }
}

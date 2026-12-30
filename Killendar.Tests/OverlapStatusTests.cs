using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Killendar.Models;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>What the status bar says about a saved appointment that overlaps another one, in the app's own translations.</summary>
    [Collection("Calendar settings")]
    public sealed class OverlapStatusTests
    {
        private static readonly DateTime Nine = new(2026, 10, 22, 9, 0, 0);

        [Theory]
        [InlineData("en-US", "Standup", "Added Standup. It overlaps Dentist.")]
        [InlineData("en-US", "Lunch?", "Added Lunch? It overlaps Dentist.")]
        [InlineData("en-US", "Call Acme Inc.", "Added Call Acme Inc. It overlaps Dentist.")]
        [InlineData("de-DE", "Standup", "Standup hinzugefügt. Überschneidet sich mit Dentist.")]
        [InlineData("ru-RU", "Standup", "Добавлено Standup. Пересекается с «Dentist».")]
        [InlineData("zh-CN", "Standup", "已添加 Standup。与 Dentist 时间重叠。")]
        [InlineData("ja-JP", "Standup", "Standup を追加しました。Dentist と重なっています。")]
        [InlineData("hi-IN", "Standup", "Standup जोड़ा गया। यह Dentist से टकराता है।")]
        [InlineData("ur-PK", "Standup", "Standup شامل ہو گئی۔ یہ Dentist سے ٹکراتی ہے۔")]
        public void SavedAndOverlapAreTwoSentences(string language, string title, string expected) =>
            Assert.Equal(expected, SaveOver(language, title, "Dentist"));

        [Theory]
        [InlineData("en-US", "Added Standup. It overlaps Dentist and 1 more.")]
        [InlineData("fr-FR", "Standup ajouté. Il chevauche Dentist et 1 de plus.")]
        [InlineData("pl-PL", "Dodano Standup. Nakłada się na Dentist i jeszcze 1.")]
        [InlineData("cs-CZ", "Standup přidáno. Překrývá se se schůzkou Dentist a dalšími (1).")]
        [InlineData("it-IT", "Aggiunto Standup. Si sovrappone a Dentist e ad altri (1).")]
        [InlineData("tr-TR", "Standup eklendi. Dentist ve 1 randevu ile daha çakışıyor.")]
        [InlineData("ur-PK", "Standup شامل ہو گئی۔ یہ Dentist اور مزید 1 سے ٹکراتی ہے۔")]
        [InlineData("bn", "Standup যোগ করা হয়েছে। এটির সময় Dentist ও আরও 1টির সাথে ওভারল্যাপ করে।")]
        public void TheCountReadsRightForOneMore(string language, string expected) =>
            Assert.Equal(expected, SaveOver(language, "Standup", "Dentist", "Review"));

        [Fact]
        public void EveryLanguageEndsTheOverlapSentence()
        {
            string[] files = Directory.GetFiles(Strings, "*.xaml");
            Assert.Equal(30, files.Length);
            foreach (string file in files)
            {
                if (file.EndsWith("th-TH.xaml")) continue;   // Thai has no full stop, a space ends its sentences
                var words = Words(Path.GetFileNameWithoutExtension(file));
                foreach (string key in new[] { "Str_Status_Overlaps", "Str_Status_OverlapsMore" })
                    Assert.True(".。।۔".IndexOf(words[key].Last()) >= 0, Path.GetFileName(file) + " " + key + ": " + words[key]);
            }
        }

        private static string SaveOver(string language, string title, params string[] others)
        {
            using var fixture = new AppointmentFixture();
            for (int i = 0; i < others.Length; i++)
                fixture.Store.Add(new CalendarEvent { Title = others[i], Start = Nine.AddMinutes(10 * i), End = Nine.AddHours(1) });
            fixture.View.Words = Words(language);
            fixture.Editor.NewAt(Nine);
            fixture.View.FieldTitle = title;
            fixture.Editor.Save();
            return fixture.View.LastStatus;
        }

        private static string Strings
        {
            get
            {
                var root = new DirectoryInfo(AppContext.BaseDirectory);
                while (root != null && !File.Exists(Path.Combine(root.FullName, "Strings", "en-US.xaml"))) root = root.Parent;
                return Path.Combine(root!.FullName, "Strings");
            }
        }

        private static Dictionary<string, string> Words(string language)
        {
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            return XDocument.Load(Path.Combine(Strings, language + ".xaml")).Root!.Elements()
                .Where(e => e.Attribute(x + "Key") != null).ToDictionary(e => e.Attribute(x + "Key")!.Value, e => e.Value);
        }
    }
}

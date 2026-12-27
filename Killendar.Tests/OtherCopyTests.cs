using System;
using System.Collections.Generic;
using System.IO;
using Killendar.Services;
using KillerFamily.Deployment;
using Microsoft.Win32;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>Killendar can be installed for one account and for everyone at once. Removing one copy leaves what belongs to
    /// the other. The keys here are made up for the test and deleted after it.</summary>
    public sealed class OtherCopyTests : IDisposable
    {
        private const string Own = @"C:\Users\pat\AppData\Local\Programs\Killendar\Killendar.exe";
        private const string Everyone = @"C:\Program Files\Killendar\Killendar.exe";
        private const string Icon = @"C:\Users\pat\Desktop\Killendar.lnk";

        private readonly string _path = @"Software\KillendarTests\" + Guid.NewGuid().ToString("N");
        private readonly RegistryKey _key;

        public OtherCopyTests()
        {
            _key = Registry.CurrentUser.CreateSubKey(_path);
            _key.SetValue("Installed", 1);
            _key.SetValue("InstallPath", Own);
            _key.SetValue("Version", "2.0.2");
        }

        public void Dispose()
        {
            _key.Dispose();
            Registry.CurrentUser.DeleteSubKeyTree(_path, throwOnMissingSubKey: false);
        }

        [Fact]
        public void AnUninstallTakesOnlyItsOwnMarks()
        {
            _key.SetValue("Theme", "Light");
            using (var more = _key.CreateSubKey("More")) more.SetValue("0", "a");

            OtherCopy.RemoveMarks(Registry.CurrentUser, _path);

            Assert.Equal("Light", _key.GetValue("Theme"));
            using var kept = _key.OpenSubKey("More");
            Assert.Equal("a", kept?.GetValue("0"));
            foreach (string mark in new[] { "Installed", "InstallPath", "Version" }) Assert.Null(_key.GetValue(mark));
        }

        [Fact]
        public void NoEmptyKeyIsLeftBehind()
        {
            OtherCopy.RemoveMarks(Registry.CurrentUser, _path);
            using (var left = Registry.CurrentUser.OpenSubKey(_path)) Assert.Null(left);

            OtherCopy.RemoveMarks(Registry.CurrentUser, _path);   // nothing there is fine too
        }

        [Theory]
        [InlineData("\"" + Own + "\" --minimized", false)]
        [InlineData("\"" + Own + "\"", false)]
        [InlineData(Own + " --minimized", false)]
        [InlineData("\"c:\\users\\PAT\\appdata\\local\\programs\\killendar\\KILLENDAR.EXE\" --minimized", false)]
        [InlineData("\"" + Everyone + "\" --minimized", true)]
        [InlineData("\"D:\\Tools\\Killendar.exe\" --minimized", true)]
        [InlineData("\"" + Own + ".bak\" --minimized", true)]
        public void StartingWithWindowsEndsOnlyForTheCopyThatGoes(string command, bool stays)
        {
            string real = StartupRegistration.RunKeyPath;
            StartupRegistration.RunKeyPath = _path;
            try
            {
                _key.SetValue("Killendar", command);
                OtherCopy.StopStarting("Killendar", Own);
                Assert.Equal(stays ? command : null, _key.GetValue("Killendar"));
            }
            finally { StartupRegistration.RunKeyPath = real; }
        }

        [Theory]
        [InlineData(Own, true, true)]
        [InlineData(Everyone, true, false)]
        [InlineData(null, true, false)]        // it can't be read, so it may be the other copy's
        [InlineData(Everyone, false, true)]    // the last copy takes it whatever it opens
        [InlineData(null, false, true)]
        public void AnUninstallTakesTheIconUnlessItIsTheOtherCopys(string? opens, bool other, bool goes)
            => Assert.Equal(goes, OtherCopy.IconGoes(opens, Own, other));

        [Theory]
        [InlineData(Own, true, true)]          // the removed copy's icon opens the one that stays from then on
        [InlineData(Everyone, true, false)]
        [InlineData(null, true, false)]        // there was none
        [InlineData(Own, false, false)]        // nothing was removed
        public void WhenOneCopyReplacesTheOtherTheIconGoesOver(string? opens, bool removes, bool made)
        {
            var calls = new List<string>();
            Assert.Equal(removes, OtherCopy.Replace(Icon, Own, Everyone, _ => opens,
                () => { calls.Add("remove"); return removes; }, (link, target) => calls.Add(link + " -> " + target)));
            Assert.Equal(made ? new[] { "remove", Icon + " -> " + Everyone } : new[] { "remove" }, calls);
        }

        // The uninstall itself changes the real registry, so what it calls is read from its source.
        [Fact]
        public void TheUninstallAndTheRepairAskWhoseItIs()
        {
            string? root = AppContext.BaseDirectory;
            while (root != null && !File.Exists(Path.Combine(root, "Killendar.csproj"))) root = Path.GetDirectoryName(root);
            string code = File.ReadAllText(Path.Combine(root!, "App.Installation.cs"));
            string uninstall = code.Substring(code.IndexOf("private static void RemoveUninstallIntegration(", StringComparison.Ordinal));
            Assert.Contains("OtherCopy.IconGoes(", uninstall);
            Assert.Contains("OtherCopy.StopStarting(", uninstall);
            Assert.Contains("OtherCopy.RemoveMarks(hive, RegKey)", uninstall);
            Assert.DoesNotContain("DeleteSubKeyTree(RegKey", code);
            Assert.DoesNotContain("StartupRegistration.Set(", uninstall);
            Assert.Contains("if (!File.Exists(InstallExe))", uninstall);   // the account's file types stay with its own copy
            string repair = code.Substring(code.IndexOf("internal static void OfferInstallConflictRepair(", StringComparison.Ordinal));
            Assert.Contains("OtherCopy.Replace(", repair.Substring(0, repair.IndexOf("RemoveMachineInstallConflict()", StringComparison.Ordinal)));
        }
    }
}

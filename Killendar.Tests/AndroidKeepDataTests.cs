using System;
using System.IO;
using System.Xml.Linq;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>The phone keeps the calendars in the app's own storage, which Android wipes when the app is
    /// uninstalled. hasFragileUserData makes Android ask whether to keep it, so an uninstall (or a reinstall
    /// to get past a broken install) does not silently take every event with it. Updates keep it anyway.</summary>
    public sealed class AndroidKeepDataTests
    {
        private const string Manifest = @"Android\AndroidManifest.xml";

        [Fact]
        public void UninstallingTheAppOffersToKeepTheCalendars()
        {
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var application = XDocument.Load(Path.Combine(FindRepoRoot(), Manifest)).Root!.Element("application")!;
            Assert.Equal("true", (string?)application.Attribute(android + "hasFragileUserData"));
        }

        private static string FindRepoRoot()
        {
            string? dir = AppContext.BaseDirectory;
            while (dir != null && !File.Exists(Path.Combine(dir, Manifest))) dir = Path.GetDirectoryName(dir);
            return dir ?? throw new DirectoryNotFoundException(Manifest + " not found above the test output.");
        }
    }
}

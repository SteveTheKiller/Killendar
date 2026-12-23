using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Killendar.Services;
using Xunit;

namespace Killendar.Screens.Tests
{
    /// <summary>What the app's entry on Google Play says about it: that it sends nothing, and that it never updates
    /// itself, which only the store may do there. The .apk from GitHub is the same app. Whoever makes one of these
    /// fail has to change the data safety and permission answers on Google Play before the next upload.</summary>
    public sealed class PlayTests
    {
        [Fact]
        public void TheAppAsksAndroidForNothingElse()
        {
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var asked = XDocument.Load(Path.Combine(Repo(), "Android", "AndroidManifest.xml")).Root!.Elements()
                .Where(e => e.Name.LocalName.StartsWith("uses-permission", StringComparison.Ordinal)).Select(e => (string)e.Attribute(android + "name")!);
            Assert.Equal(new[] { "POST_NOTIFICATIONS", "RECEIVE_BOOT_COMPLETED", "SCHEDULE_EXACT_ALARM", "USE_BIOMETRIC", "USE_EXACT_ALARM", "VIBRATE" },
                asked.Select(a => a.Replace("android.permission.", "", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        }

        [Theory]
        [InlineData(typeof(AppView))]
        [InlineData(typeof(EventStore))]
        public void TheAppHasNoUpdaterAndNothingThatReachesTheInternet(Type part)
        {
            var assembly = part.Assembly;
            Assert.Empty(assembly.GetTypes().Where(t => t.Name.Contains("Update", StringComparison.Ordinal)).Select(t => t.FullName));
            string[] network = ["System.Net.Http", "System.Net.Requests", "System.Net.Sockets", "System.Net.WebClient", "System.Net.WebSockets.Client"];
            Assert.Empty(assembly.GetReferencedAssemblies().Select(a => a.Name!).Intersect(network));
        }

        private static string Repo([CallerFilePath] string here = "") => Path.GetDirectoryName(Path.GetDirectoryName(here))!;
    }
}

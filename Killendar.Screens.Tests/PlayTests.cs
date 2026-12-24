using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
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
            Assert.Equal(new[] { "ACCESS_NETWORK_STATE", "INTERNET", "POST_NOTIFICATIONS", "RECEIVE_BOOT_COMPLETED", "SCHEDULE_EXACT_ALARM", "USE_BIOMETRIC", "USE_EXACT_ALARM" },
                asked.Select(a => a.Replace("android.permission.", "", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        }

        [Theory]
        [InlineData(typeof(AppView))]
        [InlineData(typeof(EventStore))]
        public void TheAppHasNoUpdater(Type part) =>
            Assert.Empty(part.Assembly.GetTypes().Where(t => t.Name.Contains("Update", StringComparison.Ordinal)).Select(t => t.FullName));

        /// <summary>The sync core is the only part that can reach the internet, and it's asked for a way there in one place. The
        /// screens know sync, but no way to anywhere. SyncPageTests watches that nobody asks before somebody turns sync on.</summary>
        [Fact]
        public void OnlySyncReachesTheInternet()
        {
            string[] network = ["System.Net.Http", "System.Net.Requests", "System.Net.Sockets", "System.Net.WebClient", "System.Net.WebSockets.Client"];
            Assert.Empty(typeof(AppView).Assembly.GetReferencedAssemblies().Select(a => a.Name!).Intersect(network));

            string[] words = ["System.Net.Http", "HttpClient", "WebRequest", "WebClient", "TcpClient", "UdpClient", "Socket"]; char slash = Path.DirectorySeparatorChar;
            var code = new[] { "Engine", "Screens", "Android" }.SelectMany(f => Directory.GetFiles(Path.Combine(Repo(), f), "*.cs", SearchOption.AllDirectories))
                .Where(f => !f.Contains($"{slash}obj{slash}", StringComparison.Ordinal) && !f.Contains($"{slash}bin{slash}", StringComparison.Ordinal)).ToArray(); Assert.True(code.Length > 50, $"{code.Length} files");
            Assert.DoesNotContain(code, f => words.Any(File.ReadAllText(f).Contains));

            using var file = new PEReader(File.OpenRead(typeof(AppView).Assembly.Location)); var uses = file.GetMetadataReader();
            string[] ways = ["SyncServer", "SyncFolder", "SyncDisk", "SyncVault"];
            Assert.Empty(uses.TypeReferences.Select(uses.GetTypeReference).Where(t => uses.GetString(t.Namespace) == "KillerFamily.Sync").Select(t => uses.GetString(t.Name)).Intersect(ways));
            var asks = code.Where(f => !f.Contains($"{slash}Engine{slash}", StringComparison.Ordinal) && ways.Append("CalendarSync.Means").Append("new SyncMeans").Any(File.ReadAllText(f).Contains));
            Assert.Equal("PhoneSync.cs", Path.GetFileName(Assert.Single(asks)));
        }

        /// <summary>Android and Google Play replace the app only with a version code at least as high. The .apk has
        /// two zeros where a bundle has its upload, so every bundle of its version is above it, and it is above every
        /// bundle of the version before.</summary>
        [Theory]
        [InlineData("2.0.2", "-p:ForRelease=true", "2000200")]
        [InlineData("2.0.2", "-p:ForPlay=true -p:PlayUpload=1", "2000201")]
        [InlineData("2.0.2", "-p:ForPlay=true -p:PlayUpload=99", "2000299")]
        [InlineData("2.0.3", "-p:ForRelease=true", "2000300")]
        [InlineData("2.10.0", "-p:ForRelease=true", "2100000")]
        public void TheApkAndThePlayCopyCanUpdateEachOther(string version, string build, string code) =>
            Assert.Equal(code, OfTheBuild("ApplicationVersion", $"-p:AppVersion={version} {build}"));

        /// <summary>The number on About is for comparing with the one on GitHub. Google Play makes the files that it
        /// installs, so theirs is on no list. With FOR_PLAY the app names no file, and About leaves the line out.</summary>
        [Theory]
        [InlineData("-p:ForPlay=true -p:PlayUpload=1", true)]
        [InlineData("-p:ForRelease=true", false)]
        [InlineData("", false)]
        public void OnlyThePlayCopyHasNoSumOnAbout(string build, bool leftOut) =>
            Assert.Equal(leftOut, OfTheBuild("DefineConstants", build).Split(';').Contains("FOR_PLAY"));

        // Reading it needs no Android tools, and outside the project's folder no particular SDK.
        private static string OfTheBuild(string property, string build)
        {
            string project = Path.Combine(Repo(), "Android", "Killendar.Android.csproj");
            var start = new System.Diagnostics.ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
                $"msbuild \"{project}\" -getProperty:{property} -p:Configuration=Release {build}")
            { RedirectStandardOutput = true, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() };
            using var run = System.Diagnostics.Process.Start(start)!;
            string found = run.StandardOutput.ReadToEnd().Trim();
            run.WaitForExit();
            Assert.Equal(0, run.ExitCode);
            return found;
        }

        internal static string Repo([CallerFilePath] string here = "") => Path.GetDirectoryName(Path.GetDirectoryName(here))!;
    }
}

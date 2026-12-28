#if !DEBUG
using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Killendar.Shell;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>What people download doesn't say in which folder it was built (Directory.Build.props). A debug build may.</summary>
    public sealed class BuildFolderTests
    {
        [Theory]
        [InlineData("Killendar.exe")]
        [InlineData("Killendar.Engine.dll")]
        public void AShippedFileDoesNotNameTheFolderItWasBuiltIn(string file)
        {
            string built = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file), Encoding.GetEncoding(28591));
            string root = Path.GetDirectoryName(Path.GetDirectoryName(Here()))!;
            Assert.DoesNotContain(root, built, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(string.Join("\0", root.ToCharArray()), built, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The debug file beside a build marks it as one that was never released. Without it, trying a build
        /// whose changelog is dated would use up the What's new card of the released app.</summary>
        [Fact]
        public void ABuildInItsFolderStillCountsAsATestBuild()
        {
            Assert.True(WhatsNewBuild.IsUnreleased(typeof(App).Assembly, "2.0.1"));
        }

        private static string Here([CallerFilePath] string path = "") => path;
    }
}
#endif

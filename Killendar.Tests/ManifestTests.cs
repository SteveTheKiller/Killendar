using System.IO;
using System.Text;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>Without per-monitor DPI awareness Windows stretches a picture of the window, so on
    /// two monitors at different scales Killendar was blurry on one of them.</summary>
    public sealed class ManifestTests
    {
        [Fact]
        public void TheProgramDeclaresPerMonitorDpiAwareness()
        {
            string program = Encoding.ASCII.GetString(File.ReadAllBytes(typeof(App).Assembly.Location));
            Assert.Contains("PerMonitorV2, PerMonitor</dpiAwareness>", program);
            Assert.Contains("level=\"asInvoker\"", program);
        }
    }
}

// Linux/OneInstance.cs is built here as well; the Linux project has implicit usings and this one does not.
global using System;
global using System.Collections.Generic;
global using System.IO;
global using System.Threading;
using System;
using System.Collections.Generic;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>The Linux app's one-per-account rule: a second launch hands its file to the running one.</summary>
    public sealed class OneInstanceTests
    {
        // A launch while the first one is still starting is answered before the app listens for it.
        // The file it brought must wait for the app, not vanish; a newline in a Linux file name
        // must not cut it short on the way.
        [Fact]
        public void AFileHandedOverBeforeTheAppListensIsKeptForIt()
        {
            string name = "kd-test-" + Guid.NewGuid().ToString("N");
            using var first = new OneInstance(name);
            Assert.True(first.Claim(null));
            using var second = new OneInstance(name);
            Assert.False(second.Claim("/home/me/odd\nname.ics"));
            Assert.True(second.HandedOver);

            var got = new List<string>();
            first.Forwarded += got.Add;
            Assert.Equal(["/home/me/odd\nname.ics"], got);
        }
    }
}

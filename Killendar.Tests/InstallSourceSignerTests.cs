using System.Collections;
using System.Security;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>The installer's signer check. 1.4.1 compared a first install against an installed
    /// copy that did not exist, read that as an unsigned development build, and refused Killendar's
    /// own signed installer with exit 1625, on every PC and with or without a network.</summary>
    public sealed class InstallSourceSignerTests
    {
        private const string Publisher = "Open Source Developer Stephen Riley";
        private const string PinnedKey = "E09F43EEE1DF45D4FDE291303F671C978DFC992E59FAD9DF29367B7223F0A83B";

        [Fact]
        public void AFirstInstallOfTheSignedReleaseIsAccepted()
            => App.CheckInstallSource(installedExists: false, (false, ""), (true, Publisher), PinnedKey);

        [Fact]
        public void AFirstInstallOfAnUnsignedFileIsRefused()
            => Assert.Throws<SecurityException>(() => App.CheckInstallSource(false, (false, ""), (false, "(not signed)"), ""));

        [Fact]
        public void AFirstInstallSignedBySomeoneElseIsRefused()
            => Assert.Throws<SecurityException>(() => App.CheckInstallSource(false, (false, ""), (true, "Fabrikam Inc"), PinnedKey));

        [Fact]
        public void AnInstallOverTheSignedCopyIsAccepted()
            => App.CheckInstallSource(true, (true, Publisher), (true, Publisher), PinnedKey);

        [Fact]
        public void AnInstallOverTheSignedCopyBySomeoneElseIsRefused()
            => Assert.Throws<SecurityException>(() => App.CheckInstallSource(true, (true, Publisher), (true, "Fabrikam Inc"), PinnedKey));

        // KD-SEC-06: a certificate that only carries the publisher's name is not the publisher.
        [Fact]
        public void AnInstallerWithThePublisherNameOnAnotherKeyIsRefused()
            => Assert.Throws<SecurityException>(() => App.CheckInstallSource(false, (false, ""), (true, Publisher), new string('A', 64)));

        // ---- Elevated modes (KD-SEC-06) ----

        [Fact]
        public void AnElevatedModeRefusedAtTheDoorNeverRuns()
        {
            bool ran = false;
            int exit = App.RunElevatedMode(() => throw new SecurityException("injected"), () => { ran = true; return 0; });
            Assert.False(ran);
            Assert.Equal(KillerFamily.Deployment.InstallerExitCodes.SecurityRejected, exit);
        }

        [Fact]
        public void AnElevatedModeRunsAfterTheDoorCheck()
        {
            var order = new System.Collections.Generic.List<string>();
            int exit = App.RunElevatedMode(() => order.Add("enter"), () => { order.Add("mode"); return 7; });
            Assert.Equal(new[] { "enter", "mode" }, order);
            Assert.Equal(7, exit);
        }

        [Fact]
        public void TheRuntimeInjectionVariablesAreNamed()
        {
            var environment = new Hashtable
            {
                ["COR_ENABLE_PROFILING"] = "1", ["COR_PROFILER_PATH_64"] = @"C:\x.dll", ["DOTNET_ROOT"] = @"C:\r",
                ["DOTNET_STARTUP_HOOKS"] = "", ["PATH"] = @"C:\Windows",
            };
            Assert.Equal(new[] { "COR_ENABLE_PROFILING", "COR_PROFILER_PATH_64", "DOTNET_ROOT" },
                ElevatedStart.InjectedVariables(environment));
        }
    }
}

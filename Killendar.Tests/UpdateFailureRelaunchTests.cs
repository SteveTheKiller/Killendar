using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>The app has already closed when the update helper finds that it can't go on. It starts the installed copy again
    /// instead of leaving nothing running.</summary>
    public sealed class UpdateFailureRelaunchTests
    {
        private static string HashOf(string text)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text))).Replace("-", "");
        }

        // Runs the real helper with only the publisher check and the steps that start a program replaced, so nothing opens.
        // publishWithWarning lets the update go through, fails the registry record (a warning) and then the relaunch.
        private static (int exit, bool relaunched, string? report) Run(bool elevated, bool holdLease = false,
            bool targetChanged = false, bool unsignedTarget = false, bool publishWithWarning = false)
        {
            string root = Path.Combine(TestScratch.Root, "relaunch-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            // Another install or update of this folder, holding its lease while the helper runs.
            using var held = holdLease ? new System.Threading.Mutex(false, KillerFamily.Deployment.InstallerExitCodes.MutexName("Killendar", root)) : null;
            if (held != null) Assert.True(held.WaitOne(0));
            try
            {
                string download = Path.Combine(root, "download.exe"), target = Path.Combine(root, "Killendar.exe"), relaunched = Path.Combine(root, "relaunched.txt");
                File.WriteAllText(download, "release bytes");
                File.WriteAllText(target, "installed bytes");
                UpdateImagePublication.RememberVerified(download, HashOf("release bytes"), new string('A', 40));
                string overrides = "$ops.Publisher = { param($path, $plan) $true }\n$ops.ShowReport = { param($path) }\n"
                    + (publishWithWarning
                        ? "$ops.Relaunch = { param($plan) throw 'There is no desktop to start it on.' }\n"
                          + "$ops.Metadata = { param($plan) throw 'The registry refused the version.' }\n"
                        : "$ops.Relaunch = { param($plan) [IO.File]::WriteAllText('" + relaunched + "', 'started') }\n")
                    + "$ops.RelaunchInstalled = { param($plan) & $ops.Relaunch $plan }\n$ops.Releases = { param($url) }\n"
                    // The stand-in installed copy carries no signature, so its certificate is replaced too.
                    + "$ops.VerifiedTargetThumb = { param($path, $signer) '" + (unsignedTarget ? "" : new string('A', 40)) + "' }\n";
                string script = UpdateImagePublication.Script(download, target, elevated, "https://example.invalid/", "Killendar", showReport: true,
                    overrides: overrides, originalHash: targetChanged ? new string('C', 64) : HashOf("installed bytes"));
                string file = Path.Combine(root, "helper.ps1");
                File.WriteAllText(file, script, new System.Text.UTF8Encoding(true));
                using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                    "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + file + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
                var errors = process.StandardError.ReadToEndAsync();
                process.StandardOutput.ReadToEnd();
                Assert.True(process.WaitForExit(120000), errors.Result);
                string report = download + ".recovery.txt";
                return (process.ExitCode, File.Exists(relaunched), File.Exists(report) ? File.ReadAllText(report) : null);
            }
            finally
            {
                held?.ReleaseMutex();
                Directory.Delete(root, true);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ABusyFolderReopensTheInstalledCopy(bool elevated)
        {
            var (exit, relaunched, _) = Run(elevated, holdLease: true);
            Assert.Equal(1618, exit);
            Assert.True(relaunched, "Nothing was started after another install held the folder.");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AChangedInstalledCopyIsReopenedNotReplaced(bool elevated)
        {
            var (exit, relaunched, _) = Run(elevated, targetChanged: true);
            Assert.Equal(1618, exit);
            Assert.True(relaunched, "Nothing was started after the installed copy had changed.");
        }

        /// <summary>Only a copy with the publisher's signature is started again.</summary>
        [Fact]
        public void AChangedUnsignedCopyIsNotStarted()
        {
            var (exit, relaunched, _) = Run(false, targetChanged: true, unsignedTarget: true);
            Assert.Equal(1618, exit);
            Assert.False(relaunched, "An unsigned copy was started.");
        }

        /// <summary>The update went in, the registry didn't take its version, and the app couldn't be reopened: the report says both.</summary>
        [Fact]
        public void ARelaunchFailureKeepsTheEarlierWarning()
        {
            var (exit, _, report) = Run(false, publishWithWarning: true);
            Assert.Equal(0, exit);
            Assert.Contains("The registry refused the version.", report);
            Assert.Contains("There is no desktop to start it on.", report);
        }
    }
}

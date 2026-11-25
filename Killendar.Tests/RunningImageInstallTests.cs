using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>The silent install copies the image this process mapped, not the file at its path
    /// (KSH-SEC-02): another local user could swap that file while an elevated install runs.</summary>
    public sealed class RunningImageInstallTests
    {
        private static byte[] Hash(Stream stream) { using var sha = SHA256.Create(); return sha.ComputeHash(stream); }

        [Fact]
        public void TheRunningImageIsTheMappedExe()
        {
            string exe = Process.GetCurrentProcess().MainModule!.FileName;
            using var image = ExecutableDeployment.OpenRunningImage();
            byte[] held = Hash(image);
            using (var onDisk = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                Assert.Equal(Hash(onDisk), held);
        }

        [Fact]
        public void AnUnsignedRunningImageIsNeverPublishedWhenASignatureIsRequired()
        {
            string folder = Path.Combine(TestScratch.Root, "running-image-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string destination = Path.Combine(folder, "Killendar.exe");
                if (CodeSignature.GetSignerInfo(Process.GetCurrentProcess().MainModule!.FileName).valid) return;
                Assert.Throws<System.Security.SecurityException>(() => ExecutableDeployment.InstallRunningImage(destination, requireSignature: true));
                Assert.False(File.Exists(destination));
                Assert.Empty(Directory.GetFiles(folder));
            }
            finally { Directory.Delete(folder, true); }
        }

        [Fact]
        public void TheRunningImageIsPublishedByteForByte()
        {
            string folder = Path.Combine(TestScratch.Root, "running-image-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string destination = Path.Combine(folder, "Killendar.exe");
                ExecutableDeployment.InstallRunningImage(destination, requireSignature: false);
                using var image = ExecutableDeployment.OpenRunningImage();
                using var copy = File.OpenRead(destination);
                Assert.True(Hash(image).SequenceEqual(Hash(copy)));
            }
            finally { Directory.Delete(folder, true); }
        }
    }
}

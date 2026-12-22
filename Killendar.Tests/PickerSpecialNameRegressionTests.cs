using Killendar.Services;
using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace Killendar.Tests
{
    // A Uri built from a DOS path reads '#' as a fragment and a valid %xx as an escape, so the
    // picker's thumbnails silently fell back to the type icon for those names.
    public sealed class PickerSpecialNameRegressionTests
    {
        private const string OnePixelPng = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

        [Theory]
        [InlineData("plain.png")]
        [InlineData("photo #3.png")]
        [InlineData("a%20b.png")]
        public void ThumbnailDecodesWhateverTheFileName(string name)
        {
            string folder = Path.Combine(TestScratch.Root, "thumbs-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, name);
                File.WriteAllBytes(path, Convert.FromBase64String(OnePixelPng));
                Assert.NotNull(ShellIcons.Thumbnail(path, 16));
            }
            finally { Directory.Delete(folder, true); }
        }

        /// <summary>Opening a OneDrive picture that is not on this PC downloads it, so the list leaves it
        /// alone until it is here.</summary>
        [Fact]
        public void AnOnlineOnlyPictureIsNotReadUntilItIsHere() => InFolder(folder =>
        {
            string path = Path.Combine(folder, "cloud.png");
            File.WriteAllBytes(path, Convert.FromBase64String(OnePixelPng));
            File.SetAttributes(path, FileAttributes.Offline);
            Assert.Null(ShellIcons.Thumbnail(path, 96));
            File.SetAttributes(path, FileAttributes.Normal);
            Assert.NotNull(ShellIcons.Thumbnail(path, 96));
        });

        /// <summary>A phone stores a portrait photo on its side, with a tag that says which way to turn it.</summary>
        [Fact]
        public void APhonePhotoStandsUpright() => InFolder(folder =>
        {
            string path = Path.Combine(folder, "portrait.jpg");
            var tags = new BitmapMetadata("jpg");
            tags.SetQuery("/app1/ifd/{ushort=274}", (ushort)6);
            var stored = BitmapSource.Create(400, 200, 96, 96, PixelFormats.Bgr24, null, new byte[400 * 200 * 3], 400 * 3);
            var encoder = new JpegBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(stored, null, tags, null));
            using (var file = File.Create(path)) encoder.Save(file);

            var shown = Assert.IsAssignableFrom<BitmapSource>(ShellIcons.Thumbnail(path, 96));
            Assert.Equal(48, shown.PixelWidth);
            Assert.Equal(96, shown.PixelHeight);
        });

        private static void InFolder(Action<string> check)
        {
            string folder = Path.Combine(TestScratch.Root, "thumbs-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try { check(folder); }
            finally { Directory.Delete(folder, true); }
        }
    }
}

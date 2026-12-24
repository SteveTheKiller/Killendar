using Android.Content;
using Android.Net;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using Killendar.Services;
using KillerFamily.Sync;
using CipherMode = Javax.Crypto.CipherMode;

namespace Killendar.Phone
{
    /// <summary>
    /// The way to the other devices, and what this phone needs for it. Nothing here connects by itself: a calendar that nobody
    /// has turned sync on for never asks for a way.
    /// </summary>
    internal static class PhoneSync
    {
        private static readonly Lazy<SyncMeans> One = new(() =>
        {
            var seal = new PhoneSeal();
            try { seal.ForgetIfKeyIsGone(CalendarSync.Folder); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Android.Util.Log.Error("Killendar", ex.ToString()); }
            return CalendarSync.Means(seal);
        });

        /// <summary>One for the whole app, because a window and a check in the background must never sync twice at once.</summary>
        internal static SyncMeans Means => One.Value;
    }

    /// <summary>
    /// Tells whether the phone has a network. .NET can't: it takes one of Android's own pretend networks, which are always there,
    /// for a real one.
    /// </summary>
    internal sealed class NetworkWatch : ConnectivityManager.NetworkCallback
    {
        private readonly ConnectivityManager _manager;
        private readonly Action<bool> _now;

        internal NetworkWatch(Context context, Action<bool> now)
        {
            (_manager, _now) = ((ConnectivityManager)context.GetSystemService(Context.ConnectivityService)!, now);
            now(_manager.ActiveNetwork != null);
            _manager.RegisterDefaultNetworkCallback(this);
        }

        public override void OnAvailable(Network network) => _now(true);
        public override void OnLost(Network network) => _now(false);

        protected override void Dispose(bool disposing)
        {
            if (disposing) _manager.UnregisterNetworkCallback(this);
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Seals this device's keys with one that the phone's secure hardware keeps and never gives out. It needs no finger and no
    /// open screen, because a check in the background has nobody to ask. The calendar's own password is something else.
    /// </summary>
    internal sealed class PhoneSeal : ISyncSeal
    {
        private const string Store = "AndroidKeyStore", Way = "AES/GCM/NoPadding", Alias = "killendar-sync", Probe = "killendar-sync-probe";
        private const int TagBits = 128;

        public byte[] Seal(byte[] secret, byte[] what) => Try(() =>
        {
            var cipher = Cipher.GetInstance(Way)!;
            cipher.Init(CipherMode.EncryptMode, Keys().GetKey(Alias, null) ?? Make(Alias));
            cipher.UpdateAAD(what);
            byte[] sealed_ = cipher.DoFinal(secret)!, start = cipher.GetIV()!;
            return (byte[])[(byte)start.Length, .. start, .. sealed_];
        });

        // A key that's missing is never made here. The new one couldn't open anything, and the next save would write over
        // what the old one can still open.
        public byte[] Open(byte[] bytes, byte[] what) => Try(() =>
        {
            if (bytes.Length < 1 || bytes.Length < 1 + bytes[0]) throw new SyncSecretsException("A file with this device's keys is damaged.");
            var key = Keys().GetKey(Alias, null) ?? throw new SyncSecretsException("The phone doesn't have the key for this device's keys.");
            var cipher = Cipher.GetInstance(Way)!;
            cipher.Init(CipherMode.DecryptMode, key, new GCMParameterSpec(TagBits, bytes, 1, bytes[0]));
            cipher.UpdateAAD(what);
            return cipher.DoFinal(bytes, 1 + bytes[0], bytes.Length - 1 - bytes[0])!;
        });

        /// <summary>
        /// The files can outlive the key. Uninstalling can keep the calendars, and these files with them, and only Android 16 was
        /// seen to keep the key too. Without it this phone isn't one of the devices anymore, and the files only stand in the way of
        /// adding it again. Android says that a key isn't there also when it just can't look, so it counts only if a new one can
        /// be found.
        /// </summary>
        internal void ForgetIfKeyIsGone(string folder)
        {
            if (!Directory.Exists(folder) || Directory.GetFiles(folder, "*.key").Length == 0 || Keys().ContainsAlias(Alias)) return;
            Make(Probe);
            try { if (!Keys().ContainsAlias(Probe) || Keys().ContainsAlias(Alias)) return; }
            finally { Keys().DeleteEntry(Probe); }
            Directory.Delete(folder, recursive: true);
        }

        private static T Try<T>(Func<T> work)
        {
            try { return work(); }
            catch (Exception ex) when (ex is GeneralSecurityException or Java.IO.IOException or ProviderException or Java.Lang.IllegalStateException)
            {
                throw new SyncSecretsException("The phone doesn't give out this device's keys.", ex);
            }
        }

        private static KeyStore Keys()
        {
            var keys = KeyStore.GetInstance(Store)!;
            keys.Load(null);
            return keys;
        }

        private static IKey Make(string alias)
        {
            var maker = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Store)!;
            maker.Init(new KeyGenParameterSpec.Builder(alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
                .SetBlockModes(KeyProperties.BlockModeGcm)
                .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
                .SetKeySize(256)
                .Build());
            return maker.GenerateKey()!;
        }
    }
}

using System.Globalization;

namespace Killendar.Features
{
    /// <summary>What a new calendar password must meet. SQLCipher's key derivation is slow on
    /// purpose, but a one-word password still falls quickly to offline guessing against a
    /// copied .kcal or backup, so very short passwords are refused when one is set or changed.
    /// Unlocking an existing calendar is never held to this.</summary>
    internal static class PasswordRules
    {
        internal const int MinimumLength = 8;

        /// <summary>Counts what the user typed as characters they see, so an emoji counts once.</summary>
        internal static bool TooShort(string password) =>
            new StringInfo(password ?? "").LengthInTextElements < MinimumLength;
    }
}

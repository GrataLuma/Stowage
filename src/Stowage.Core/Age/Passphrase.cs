using System.Text;

namespace Stowage.Core.Age;

/// <summary>
/// Converts a passphrase to bytes. The same accented letter can be typed as different Unicode sequences,
/// so new files use the NFC form.
/// </summary>
internal static class Passphrase
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static byte[] ForEncryption(string passphrase)
    {
        ArgumentException.ThrowIfNullOrEmpty(passphrase);
        return StrictUtf8.GetBytes(passphrase.Normalize(NormalizationForm.FormC));
    }

    /// <summary>NFC first, then the exact form, because another tool may have created the file.</summary>
    public static IReadOnlyList<byte[]> ForDecryption(string passphrase)
    {
        byte[] normalized = ForEncryption(passphrase);
        byte[] exact = StrictUtf8.GetBytes(passphrase);
        return normalized.AsSpan().SequenceEqual(exact) ? [normalized] : [normalized, exact];
    }
}

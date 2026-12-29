namespace Stowage.Core.Age;

/// <summary>Standard base64 without padding. Decoding accepts only the canonical form, as age requires.</summary>
internal static class Base64Unpadded
{
    public static string Encode(ReadOnlySpan<byte> data) => Convert.ToBase64String(data).TrimEnd('=');

    public static bool TryDecode(string text, out byte[] data)
    {
        data = [];
        if (text.Length % 4 == 1)
        {
            return false;
        }

        string padded = text.PadRight((text.Length + 3) / 4 * 4, '=');
        byte[] buffer = new byte[padded.Length / 4 * 3];
        if (!Convert.TryFromBase64String(padded, buffer, out int written))
        {
            return false;
        }

        // .NET ignores whitespace and non-zero trailing bits. Encoding the result again rejects both,
        // and also explicit padding in the input.
        if (Encode(buffer.AsSpan(0, written)) != text)
        {
            return false;
        }

        data = buffer[..written];
        return true;
    }
}

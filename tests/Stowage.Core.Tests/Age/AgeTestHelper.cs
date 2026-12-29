using System.Security.Cryptography;
using Stowage.Core.Age;

namespace Stowage.Core.Tests.Age;

internal static class AgeTestHelper
{
    public const string Password = "correct horse battery staple";

    /// <summary>Keeps tests fast. The real work factor is covered by the compatibility tests.</summary>
    public const int FastWorkFactor = 4;

    public static byte[] Encrypt(
        byte[] plaintext,
        string password = Password,
        ChaChaPolyImplementation implementation = ChaChaPolyImplementation.Automatic)
    {
        using var output = new MemoryStream();
        using (var stream = new AgeEncryptStream(output, password, FastWorkFactor, implementation, leaveOpen: true))
        {
            stream.Write(plaintext);
            stream.Complete();
        }

        return output.ToArray();
    }

    public static byte[] Decrypt(
        byte[] file,
        string password = Password,
        ChaChaPolyImplementation implementation = ChaChaPolyImplementation.Automatic)
    {
        using var stream = new AgeDecryptStream(new MemoryStream(file), password, implementation);
        using var plaintext = new MemoryStream();
        stream.CopyTo(plaintext);
        return plaintext.ToArray();
    }

    /// <summary>Offset of the first payload byte, which is the payload nonce.</summary>
    public static int PayloadOffset(byte[] file)
    {
        int endMark = file.AsSpan().IndexOf("\n--- "u8);
        return endMark + 1 + file.AsSpan(endMark + 1).IndexOf((byte)'\n') + 1;
    }

    public static byte[] RandomBytes(int length) => RandomNumberGenerator.GetBytes(length);
}

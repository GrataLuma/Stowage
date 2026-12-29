using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Stowage.Core.Age;

/// <summary>Constants and key derivation shared by the encrypting and decrypting stream.</summary>
internal static class AgePayload
{
    public const int ChunkSize = 64 * 1024;
    public const int EncryptedChunkSize = ChunkSize + ChaChaPoly.TagSize;
    public const int NonceSize = 16;

    public static ChaChaPoly CreateCipher(
        ReadOnlySpan<byte> fileKey,
        ReadOnlySpan<byte> nonce,
        ChaChaPolyImplementation implementation)
    {
        Span<byte> key = stackalloc byte[ChaChaPoly.KeySize];
        HKDF.DeriveKey(HashAlgorithmName.SHA256, fileKey, key, nonce, "payload"u8);
        ChaChaPoly cipher = ChaChaPoly.Create(key, implementation);
        CryptographicOperations.ZeroMemory(key);
        return cipher;
    }

    /// <summary>11 bytes of big-endian chunk counter followed by the final chunk flag.</summary>
    public static void WriteChunkNonce(Span<byte> nonce, long chunkIndex, bool isFinal)
    {
        nonce.Clear();
        BinaryPrimitives.WriteInt64BigEndian(nonce.Slice(3, sizeof(long)), chunkIndex);
        nonce[^1] = isFinal ? (byte)1 : (byte)0;
    }
}

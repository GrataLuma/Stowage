using System.Security.Cryptography;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Parameters;
using BcChaCha20Poly1305 = Org.BouncyCastle.Crypto.Modes.ChaCha20Poly1305;

namespace Stowage.Core.Age;

internal enum ChaChaPolyImplementation
{
    /// <summary>The operating system when it supports the algorithm, BouncyCastle otherwise.</summary>
    Automatic,
    OperatingSystem,
    BouncyCastle,
}

/// <summary>ChaCha20-Poly1305 without associated data. Ciphertext is always followed by its tag.</summary>
internal abstract class ChaChaPoly : IDisposable
{
    public const int KeySize = 32;
    public const int NonceSize = 12;
    public const int TagSize = 16;

    public static ChaChaPoly Create(
        ReadOnlySpan<byte> key,
        ChaChaPolyImplementation implementation = ChaChaPolyImplementation.Automatic)
    {
        // Windows supports the algorithm since build 20142, so no release of Windows 10 does.
        bool useOperatingSystem = implementation switch
        {
            ChaChaPolyImplementation.OperatingSystem => true,
            ChaChaPolyImplementation.BouncyCastle => false,
            _ => ChaCha20Poly1305.IsSupported,
        };

        return useOperatingSystem ? new OperatingSystemCipher(key) : new BouncyCastleCipher(key);
    }

    /// <param name="destination">Receives ciphertext and tag; <see cref="TagSize"/> bytes longer than the plaintext.</param>
    public abstract void Encrypt(ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plaintext, Span<byte> destination);

    /// <returns>False if authentication fails. The destination then holds no plaintext.</returns>
    public abstract bool TryDecrypt(ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> ciphertextAndTag, Span<byte> destination);

    public abstract void Dispose();

    private sealed class OperatingSystemCipher(ReadOnlySpan<byte> key) : ChaChaPoly
    {
        private readonly ChaCha20Poly1305 _cipher = new(key);

        public override void Encrypt(ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plaintext, Span<byte> destination) =>
            _cipher.Encrypt(nonce, plaintext, destination[..plaintext.Length], destination.Slice(plaintext.Length, TagSize));

        public override bool TryDecrypt(ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> ciphertextAndTag, Span<byte> destination)
        {
            int length = ciphertextAndTag.Length - TagSize;
            try
            {
                _cipher.Decrypt(nonce, ciphertextAndTag[..length], ciphertextAndTag[length..], destination[..length]);
                return true;
            }
            catch (AuthenticationTagMismatchException)
            {
                return false;
            }
        }

        public override void Dispose() => _cipher.Dispose();
    }

    private sealed class BouncyCastleCipher(ReadOnlySpan<byte> key) : ChaChaPoly
    {
        private readonly BcChaCha20Poly1305 _cipher = new();
        private readonly KeyParameter _key = new(key);

        public override void Encrypt(ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> plaintext, Span<byte> destination)
        {
            _cipher.Init(forEncryption: true, new ParametersWithIV(_key, nonce));
            int written = _cipher.ProcessBytes(plaintext, destination);
            _cipher.DoFinal(destination[written..]);
        }

        public override bool TryDecrypt(ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> ciphertextAndTag, Span<byte> destination)
        {
            _cipher.Init(forEncryption: false, new ParametersWithIV(_key, nonce));
            try
            {
                int written = _cipher.ProcessBytes(ciphertextAndTag, destination);
                _cipher.DoFinal(destination[written..]);
                return true;
            }
            catch (InvalidCipherTextException)
            {
                // BouncyCastle writes plaintext before it checks the tag.
                CryptographicOperations.ZeroMemory(destination);
                return false;
            }
        }

        // Nothing to release. BouncyCastle cannot erase the key, and Reset() throws before the first use.
        public override void Dispose()
        {
        }
    }
}

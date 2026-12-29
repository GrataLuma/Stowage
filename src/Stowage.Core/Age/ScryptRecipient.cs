using System.Globalization;
using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Generators;

namespace Stowage.Core.Age;

/// <summary>Wraps the file key with a passphrase (the age "scrypt" recipient type).</summary>
internal static class ScryptRecipient
{
    /// <summary>log2(N) for new files. Takes about 256 MiB of memory.</summary>
    public const int DefaultWorkFactor = 18;

    /// <summary>The highest accepted log2(N), about 1 GiB of memory. Protects against forged files.</summary>
    public const int MaxWorkFactor = 20;

    public const int FileKeySize = 16;

    private const string StanzaType = "scrypt";
    private const int SaltSize = 16;
    private const int BlockSize = 8;
    private const int Parallelism = 1;

    public static AgeStanza Wrap(
        ReadOnlySpan<byte> fileKey,
        byte[] passphrase,
        int workFactor,
        ChaChaPolyImplementation implementation)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
        byte[] body = new byte[FileKeySize + ChaChaPoly.TagSize];
        byte[] wrapKey = DeriveWrapKey(passphrase, salt, workFactor);
        try
        {
            // A constant nonce is safe because the wrap key is unique for each salt.
            using ChaChaPoly cipher = ChaChaPoly.Create(wrapKey, implementation);
            cipher.Encrypt(new byte[ChaChaPoly.NonceSize], fileKey, body);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrapKey);
        }

        return new AgeStanza(
            StanzaType,
            [Base64Unpadded.Encode(salt), workFactor.ToString(CultureInfo.InvariantCulture)],
            body);
    }

    /// <summary>Tries the passphrases in order and returns the file key.</summary>
    public static byte[] Unwrap(
        IReadOnlyList<AgeStanza> stanzas,
        IReadOnlyList<byte[]> passphrases,
        ChaChaPolyImplementation implementation)
    {
        AgeStanza? stanza = stanzas.FirstOrDefault(candidate => candidate.Type == StanzaType);
        if (stanza is null)
        {
            throw new AgeException(AgeError.NotPassphraseEncrypted, "The file is not encrypted with a passphrase.");
        }

        if (stanzas.Count != 1)
        {
            throw Invalid("A passphrase stanza must be the only stanza in the header.");
        }

        if (stanza.Arguments.Count != 2)
        {
            throw Invalid("The passphrase stanza has a wrong number of arguments.");
        }

        if (!Base64Unpadded.TryDecode(stanza.Arguments[0], out byte[] salt) || salt.Length != SaltSize)
        {
            throw Invalid("The passphrase stanza has an invalid salt.");
        }

        int workFactor = ParseWorkFactor(stanza.Arguments[1]);
        if (stanza.Body.Length != FileKeySize + ChaChaPoly.TagSize)
        {
            throw Invalid("The passphrase stanza has an invalid body.");
        }

        byte[] fileKey = new byte[FileKeySize];
        foreach (byte[] passphrase in passphrases)
        {
            byte[] wrapKey = DeriveWrapKey(passphrase, salt, workFactor);
            try
            {
                using ChaChaPoly cipher = ChaChaPoly.Create(wrapKey, implementation);
                if (cipher.TryDecrypt(new byte[ChaChaPoly.NonceSize], stanza.Body, fileKey))
                {
                    return fileKey;
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(wrapKey);
            }
        }

        throw new AgeException(
            AgeError.WrongPassphraseOrDamagedHeader,
            "The passphrase is wrong or the file is damaged.");
    }

    internal static byte[] DeriveWrapKey(byte[] passphrase, byte[] salt, int workFactor) =>
        SCrypt.Generate(
            passphrase,
            [.. "age-encryption.org/v1/scrypt"u8, .. salt],
            1 << workFactor,
            BlockSize,
            Parallelism,
            ChaChaPoly.KeySize);

    private static int ParseWorkFactor(string text)
    {
        if (text.Length == 0 || text[0] == '0' || !text.All(char.IsAsciiDigit))
        {
            throw Invalid("The passphrase stanza has an invalid work factor.");
        }

        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int workFactor)
            || workFactor > MaxWorkFactor)
        {
            throw new AgeException(
                AgeError.WorkFactorTooHigh,
                $"The file asks for a work factor above the limit of {MaxWorkFactor}.");
        }

        return workFactor;
    }

    private static AgeException Invalid(string message) => new(AgeError.InvalidHeader, message);
}

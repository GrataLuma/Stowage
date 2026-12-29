namespace Stowage.Core.Age;

/// <summary>Reasons why an age file cannot be decrypted.</summary>
public enum AgeError
{
    /// <summary>Not an age v1 file, or its header is malformed.</summary>
    InvalidHeader,

    /// <summary>A valid age file, but encrypted to a key instead of a passphrase.</summary>
    NotPassphraseEncrypted,

    /// <summary>The scrypt work factor exceeds the limit that protects against memory exhaustion.</summary>
    WorkFactorTooHigh,

    /// <summary>The passphrase is wrong or the header is damaged; the two cannot be told apart.</summary>
    WrongPassphraseOrDamagedHeader,

    /// <summary>The passphrase is right, but the header was modified or damaged.</summary>
    HeaderAuthenticationFailed,

    /// <summary>A payload chunk is damaged, modified or out of order.</summary>
    PayloadCorrupted,

    /// <summary>The file ends before its final chunk.</summary>
    PayloadTruncated,

    /// <summary>There is extra data after the final chunk.</summary>
    TrailingData,
}

/// <summary>The input is not a valid age file or it cannot be decrypted with the given passphrase.</summary>
public sealed class AgeException : Exception
{
    public AgeException(AgeError error, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
    }

    public AgeError Error { get; }
}

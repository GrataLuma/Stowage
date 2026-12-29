using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

namespace Stowage.Core.Age;

/// <summary>
/// Decrypts an age v1 file protected by a passphrase. Returns only data from authenticated chunks.
/// </summary>
/// <remarks>
/// The file is proven complete only when <see cref="Read(Span{byte})"/> returns zero. Until then, the data already
/// returned are authentic, but the rest of the file may be missing or damaged.
/// </remarks>
public sealed class AgeDecryptStream : Stream
{
    private readonly Stream _source;
    private readonly bool _leaveOpen;
    private readonly ChaChaPoly _cipher;
    private readonly byte[] _ciphertext = new byte[AgePayload.EncryptedChunkSize];
    private readonly byte[] _plaintext = new byte[AgePayload.ChunkSize];
    private int _position;
    private int _available;
    private long _chunkIndex;
    private bool _finalChunkRead;
    private bool _ended;
    private Exception? _failure;
    private bool _disposed;

    /// <summary>Reads the header and derives the key, which takes about a second.</summary>
    /// <exception cref="AgeException">The header is not valid or the passphrase is wrong.</exception>
    public AgeDecryptStream(Stream source, string passphrase, bool leaveOpen = false)
        : this(source, passphrase, ChaChaPolyImplementation.Automatic, leaveOpen)
    {
    }

    internal AgeDecryptStream(
        Stream source,
        string passphrase,
        ChaChaPolyImplementation implementation,
        bool leaveOpen = false)
        : this(source, UnwrapWith(passphrase, implementation), implementation, leaveOpen)
    {
    }

    /// <summary>Lets tests supply the file key of vectors that use another recipient type.</summary>
    internal AgeDecryptStream(
        Stream source,
        Func<AgeHeader, byte[]> unwrapFileKey,
        ChaChaPolyImplementation implementation,
        bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        AgeHeader header = AgeHeader.Parse(source);
        byte[] fileKey = unwrapFileKey(header);
        try
        {
            if (!header.VerifyMac(fileKey))
            {
                throw new AgeException(AgeError.HeaderAuthenticationFailed, "The file header is damaged or modified.");
            }

            byte[] nonce = new byte[AgePayload.NonceSize];
            if (source.ReadAtLeast(nonce, nonce.Length, throwOnEndOfStream: false) != nonce.Length)
            {
                throw new AgeException(AgeError.PayloadTruncated, "The file ends right after its header.");
            }

            _cipher = AgePayload.CreateCipher(fileKey, nonce, implementation);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fileKey);
        }

        _source = source;
        _leaveOpen = leaveOpen;
    }

    public override bool CanRead => !_disposed;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (buffer.IsEmpty)
        {
            return 0;
        }

        if (_position == _available && !_ended)
        {
            if (_failure is not null)
            {
                ExceptionDispatchInfo.Throw(_failure);
            }

            try
            {
                ReadChunk();
            }
            catch (Exception exception)
            {
                _failure = exception;
                throw;
            }
        }

        int count = Math.Min(buffer.Length, _available - _position);
        _plaintext.AsSpan(_position, count).CopyTo(buffer);
        _position += count;
        return count;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _cipher.Dispose();
            CryptographicOperations.ZeroMemory(_plaintext);
            if (!_leaveOpen)
            {
                _source.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private static Func<AgeHeader, byte[]> UnwrapWith(string passphrase, ChaChaPolyImplementation implementation)
    {
        IReadOnlyList<byte[]> candidates = Passphrase.ForDecryption(passphrase);
        return header =>
        {
            try
            {
                return ScryptRecipient.Unwrap(header.Stanzas, candidates, implementation);
            }
            finally
            {
                foreach (byte[] candidate in candidates)
                {
                    CryptographicOperations.ZeroMemory(candidate);
                }
            }
        };
    }

    private void ReadChunk()
    {
        _position = 0;
        _available = 0;
        int length = _source.ReadAtLeast(_ciphertext, _ciphertext.Length, throwOnEndOfStream: false);

        if (_finalChunkRead)
        {
            if (length != 0)
            {
                throw new AgeException(AgeError.TrailingData, "The file has extra data after its end.");
            }

            _ended = true;
            return;
        }

        if (length == 0)
        {
            throw new AgeException(AgeError.PayloadTruncated, "The file is incomplete.");
        }

        // A short chunk can only be the final one. A full chunk can be either, so try both nonces.
        ReadOnlySpan<byte> encrypted = _ciphertext.AsSpan(0, length);
        bool decrypted = length == _ciphertext.Length && TryDecryptChunk(encrypted, isFinal: false);
        if (!decrypted)
        {
            decrypted = length >= ChaChaPoly.TagSize && TryDecryptChunk(encrypted, isFinal: true);
            _finalChunkRead = decrypted;
        }

        if (!decrypted)
        {
            // Truncation in the middle of a chunk and a damaged final chunk look the same.
            throw new AgeException(AgeError.PayloadCorrupted, "The file is damaged or incomplete.");
        }

        int plaintextLength = length - ChaChaPoly.TagSize;
        if (plaintextLength == 0)
        {
            if (_chunkIndex != 0)
            {
                throw new AgeException(AgeError.PayloadCorrupted, "The file has an empty final chunk.");
            }

            // An empty payload would otherwise return zero bytes before the check for trailing data.
            _chunkIndex++;
            ReadChunk();
            return;
        }

        _chunkIndex++;
        _available = plaintextLength;
    }

    private bool TryDecryptChunk(ReadOnlySpan<byte> encrypted, bool isFinal)
    {
        Span<byte> nonce = stackalloc byte[ChaChaPoly.NonceSize];
        AgePayload.WriteChunkNonce(nonce, _chunkIndex, isFinal);
        return _cipher.TryDecrypt(nonce, encrypted, _plaintext);
    }
}

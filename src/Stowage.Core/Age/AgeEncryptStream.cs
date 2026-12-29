using System.Security.Cryptography;

namespace Stowage.Core.Age;

/// <summary>
/// Encrypts everything written to it into an age v1 file protected by a passphrase.
/// </summary>
/// <remarks>
/// Call <see cref="Complete"/> after the last write. Disposing the stream without it leaves the output without
/// a final chunk, so an interrupted file can never be mistaken for a valid one.
/// </remarks>
public sealed class AgeEncryptStream : Stream
{
    private readonly Stream _destination;
    private readonly bool _leaveOpen;
    private readonly ChaChaPoly _cipher;
    private readonly byte[] _plaintext = new byte[AgePayload.ChunkSize];
    private readonly byte[] _ciphertext = new byte[AgePayload.EncryptedChunkSize];
    private int _buffered;
    private long _chunkIndex;
    private bool _completed;
    private bool _faulted;
    private bool _disposed;

    /// <summary>Derives the key, which takes about a second, and writes the header.</summary>
    public AgeEncryptStream(Stream destination, string passphrase, bool leaveOpen = false)
        : this(destination, passphrase, ScryptRecipient.DefaultWorkFactor, ChaChaPolyImplementation.Automatic, leaveOpen)
    {
    }

    internal AgeEncryptStream(
        Stream destination,
        string passphrase,
        int workFactor,
        ChaChaPolyImplementation implementation = ChaChaPolyImplementation.Automatic,
        bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(destination);
        byte[] passphraseBytes = Passphrase.ForEncryption(passphrase);
        byte[] fileKey = RandomNumberGenerator.GetBytes(ScryptRecipient.FileKeySize);
        try
        {
            AgeStanza stanza = ScryptRecipient.Wrap(fileKey, passphraseBytes, workFactor, implementation);
            byte[] nonce = RandomNumberGenerator.GetBytes(AgePayload.NonceSize);
            destination.Write(AgeHeader.Serialize(stanza, fileKey));
            destination.Write(nonce);
            _cipher = AgePayload.CreateCipher(fileKey, nonce, implementation);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fileKey);
            CryptographicOperations.ZeroMemory(passphraseBytes);
        }

        _destination = destination;
        _leaveOpen = leaveOpen;
    }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => !_disposed && !_completed;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        ThrowIfNotWritable();
        while (!buffer.IsEmpty)
        {
            // A full buffer waits for more data, because only then it is certain that it is not the final chunk.
            if (_buffered == _plaintext.Length)
            {
                WriteChunk(isFinal: false);
            }

            int count = Math.Min(buffer.Length, _plaintext.Length - _buffered);
            buffer[..count].CopyTo(_plaintext.AsSpan(_buffered));
            _buffered += count;
            buffer = buffer[count..];
        }
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        Write(buffer.AsSpan(offset, count));
    }

    /// <summary>Writes the final chunk. Without it the file is not valid.</summary>
    public void Complete()
    {
        ThrowIfNotWritable();
        WriteChunk(isFinal: true);
        _destination.Flush();
        _completed = true;
    }

    /// <summary>Flushes the destination. Data of an incomplete chunk stay buffered.</summary>
    public override void Flush()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _destination.Flush();
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _cipher.Dispose();
            CryptographicOperations.ZeroMemory(_plaintext);
            if (!_leaveOpen)
            {
                _destination.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private void WriteChunk(bool isFinal)
    {
        Span<byte> nonce = stackalloc byte[ChaChaPoly.NonceSize];
        AgePayload.WriteChunkNonce(nonce, _chunkIndex, isFinal);
        Span<byte> encrypted = _ciphertext.AsSpan(0, _buffered + ChaChaPoly.TagSize);
        _cipher.Encrypt(nonce, _plaintext.AsSpan(0, _buffered), encrypted);

        // A failed write may leave part of the chunk in the destination, so the stream must not continue.
        _faulted = true;
        _destination.Write(encrypted);
        _faulted = false;

        _chunkIndex++;
        _buffered = 0;
    }

    private void ThrowIfNotWritable()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_completed)
        {
            throw new InvalidOperationException("The encrypted file is already complete.");
        }

        if (_faulted)
        {
            throw new InvalidOperationException("A previous write failed, so the encrypted file cannot continue.");
        }
    }
}

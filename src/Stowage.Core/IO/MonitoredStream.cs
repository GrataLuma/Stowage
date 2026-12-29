using System.Security.Cryptography;

namespace Stowage.Core.IO;

/// <summary>Passes data through and hashes them, reports their amount, and reacts to cancellation.</summary>
internal sealed class MonitoredStream(
    Stream inner,
    CancellationToken cancellationToken,
    IncrementalHash? hash = null,
    Action<int>? onBytes = null) : Stream
{
    /// <summary>Converts a failure of the inner stream, so that it can be told from other I/O failures.</summary>
    public Func<Exception, Exception>? WrapReadError { get; init; }

    public override bool CanRead => inner.CanRead;

    public override bool CanSeek => false;

    public override bool CanWrite => inner.CanWrite;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(Span<byte> buffer)
    {
        cancellationToken.ThrowIfCancellationRequested();
        int count;
        try
        {
            count = inner.Read(buffer);
        }
        catch (Exception exception) when (WrapReadError is not null && exception is IOException or UnauthorizedAccessException)
        {
            throw WrapReadError!(exception);
        }

        hash?.AppendData(buffer[..count]);
        onBytes?.Invoke(count);
        return count;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        cancellationToken.ThrowIfCancellationRequested();
        inner.Write(buffer);
        hash?.AppendData(buffer);
        onBytes?.Invoke(buffer.Length);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        Write(buffer.AsSpan(offset, count));
    }

    public override void Flush() => inner.Flush();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}

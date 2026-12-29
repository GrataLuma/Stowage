namespace Stowage.Core.Tests;

/// <summary>Passes calls to another stream and lets a test interfere with them.</summary>
internal sealed class TestStream(Stream inner) : Stream
{
    /// <summary>Called before each write with the number of bytes written so far. May change the data or throw.</summary>
    public Action<long, byte[]>? BeforeWrite { get; init; }

    public int MaxReadSize { get; init; } = int.MaxValue;

    private long _written;

    public override bool CanRead => inner.CanRead;

    public override bool CanSeek => false;

    public override bool CanWrite => inner.CanWrite;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        inner.Read(buffer, offset, Math.Min(count, MaxReadSize));

    public override void Write(byte[] buffer, int offset, int count)
    {
        byte[] data = buffer[offset..(offset + count)];
        BeforeWrite?.Invoke(_written, data);
        inner.Write(data, 0, data.Length);
        _written += count;
    }

    public override void Flush() => inner.Flush();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}

using Stowage.Core.IO;

namespace Stowage.Core.Backup;

/// <summary>Reading of a source file failed, as opposed to a failure of the output.</summary>
internal sealed class SourceReadException(SourceEntry entry, Exception innerException)
    : Exception(innerException.Message, innerException)
{
    public SourceEntry Entry { get; } = entry;
}

/// <summary>
/// Reads a source file and guarantees that its length stays the same, because the tar header with the length is
/// written before the content.
/// </summary>
internal sealed class SourceFileStream : Stream
{
    private readonly SourceEntry _entry;
    private readonly FileStream _file;
    private readonly byte[] _firstBlock;
    private readonly long _length;
    private readonly DateTime _lastWriteTimeUtc;
    private readonly Action<int> _onBytes;
    private readonly CancellationToken _cancellationToken;
    private long _position;

    private SourceFileStream(SourceEntry entry, FileStream file, Action<int> onBytes, CancellationToken cancellationToken)
    {
        _entry = entry;
        _file = file;
        _onBytes = onBytes;
        _cancellationToken = cancellationToken;
        _length = file.Length;
        _lastWriteTimeUtc = File.GetLastWriteTimeUtc(file.SafeFileHandle);

        // Reading the beginning now reveals most unreadable files while they can still be left out easily.
        _firstBlock = new byte[(int)Math.Min(_length, 64 * 1024)];
        int read = file.ReadAtLeast(_firstBlock, _firstBlock.Length, throwOnEndOfStream: false);
        if (read != _firstBlock.Length)
        {
            throw Changed();
        }
    }

    public DateTime LastWriteTimeUtc => _lastWriteTimeUtc;

    public override bool CanRead => true;

    // The tar writer needs to know the length in advance.
    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => _length;

    public override long Position
    {
        get => _position;
        set => throw new NotSupportedException();
    }

    /// <exception cref="SourceReadException">The file is locked or cannot be read.</exception>
    public static SourceFileStream Open(SourceEntry entry, Action<int> onBytes, CancellationToken cancellationToken)
    {
        FileStream? file = null;
        try
        {
            // Nobody may write to the file while it is being read. A file that is already open for writing
            // counts as locked, because its content could be inconsistent.
            file = new FileStream(entry.FullPath, new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.Read,
                Options = FileOptions.SequentialScan,
                BufferSize = 0,
            });
            return new SourceFileStream(entry, file, onBytes, cancellationToken);
        }
        catch (Exception exception)
        {
            file?.Dispose();
            if (exception is IOException or UnauthorizedAccessException)
            {
                throw new SourceReadException(entry, exception);
            }

            throw;
        }
    }

    public override int Read(Span<byte> buffer)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        int limit = (int)Math.Min(buffer.Length, _length - _position);
        if (limit == 0)
        {
            return 0;
        }

        int count;
        if (_position < _firstBlock.Length)
        {
            count = Math.Min(limit, _firstBlock.Length - (int)_position);
            _firstBlock.AsSpan((int)_position, count).CopyTo(buffer);
        }
        else
        {
            try
            {
                count = _file.Read(buffer[..limit]);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new SourceReadException(_entry, exception);
            }

            if (count == 0)
            {
                throw Changed();
            }
        }

        _position += count;
        _onBytes(count);
        return count;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    /// <summary>Call after reading the whole content.</summary>
    /// <exception cref="BackupException">The file is not the same as when it was opened.</exception>
    public void ThrowIfChanged()
    {
        if (_position != _length
            || _file.Length != _length
            || File.GetLastWriteTimeUtc(_file.SafeFileHandle) != _lastWriteTimeUtc)
        {
            throw Changed();
        }
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _file.Dispose();
        }

        base.Dispose(disposing);
    }

    private BackupException Changed() => new(
        BackupError.SourceChanged,
        "The file changed while it was being read.",
        FileSystemHelper.ToDisplayPath(_entry.FullPath));
}

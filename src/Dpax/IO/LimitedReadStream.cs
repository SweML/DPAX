namespace Dpax.IO;

// Leaves the source open: its lifetime belongs to the caller.
internal sealed class LimitedReadStream(
    Stream source,
    long maximumBytes
) : Stream
{
    private long _bytesRead;

    public override bool CanRead => source.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        int read = source.Read(
            buffer[..AllowedReadLength(buffer.Length)]
        );
        CountBytes(read);
        return read;
    }

    public override async ValueTask<int> ReadAsync(
        Memory<byte> buffer,
        CancellationToken cancellationToken = default
    )
    {
        int read = await source.ReadAsync(
            buffer[..AllowedReadLength(buffer.Length)],
            cancellationToken
        );
        CountBytes(read);
        return read;
    }

    public override Task<int> ReadAsync(
        byte[] buffer,
        int offset,
        int count,
        CancellationToken cancellationToken
    ) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken)
            .AsTask();

    // Read at most one byte past the limit to distinguish an exact-sized input from an oversized one.
    private int AllowedReadLength(int requested) =>
        (int)Math.Min(requested, maximumBytes - _bytesRead + 1);

    private void CountBytes(int read)
    {
        _bytesRead += read;
        if (_bytesRead > maximumBytes)
            throw new ReadLimitExceededException(maximumBytes);
    }

    public override void Flush() => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) =>
        throw new NotSupportedException();

    public override void SetLength(long value) =>
        throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException();
}

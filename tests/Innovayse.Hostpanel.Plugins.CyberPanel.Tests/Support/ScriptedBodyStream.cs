namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

/// <summary>
/// A response body that cannot seek, so the client never learns its length from it. It yields a set number of blank
/// bytes and then ends, never delivers another byte, or breaks with an <see cref="IOException"/>, which is how a test
/// shows an oversized body, a body that stops arriving and a connection that drops in the middle of a body.
/// </summary>
internal sealed class ScriptedBodyStream : Stream
{
    /// <summary>
    /// Whether the stream waits forever, instead of ending, once the bytes are delivered.
    /// </summary>
    private readonly bool _stallAtEnd;

    /// <summary>
    /// Whether the stream breaks with an <see cref="IOException"/>, instead of ending, once the bytes are delivered.
    /// </summary>
    private readonly bool _breakAtEnd;

    /// <summary>Completes when the stream has started to wait for a byte that never comes.</summary>
    private readonly TaskCompletionSource _stalled = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>How many blank bytes are left to deliver.</summary>
    private long _remaining;

    /// <summary>How many times the client asked the stream for bytes.</summary>
    private int _reads;

    /// <summary>Initializes the stream.</summary>
    /// <param name="length">How many blank bytes it delivers.</param>
    /// <param name="stallAtEnd">Whether it waits forever, instead of ending, after the last byte.</param>
    /// <param name="breakAtEnd">Whether it breaks with an <see cref="IOException"/>, instead of ending.</param>
    public ScriptedBodyStream(long length, bool stallAtEnd, bool breakAtEnd = false)
    {
        _remaining = length;
        _stallAtEnd = stallAtEnd;
        _breakAtEnd = breakAtEnd;
    }

    /// <summary>
    /// Gets a task that completes when the stream has started to wait, so a test moves the clock only once the reader
    /// is blocked.
    /// </summary>
    public Task Stalled => _stalled.Task;

    /// <summary>Gets how many times the client asked the stream for bytes.</summary>
    public int Reads => _reads;

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        _reads++;
        if (_remaining == 0)
        {
            if (_breakAtEnd)
            {
                throw new IOException("The connection was reset by the peer.");
            }

            if (_stallAtEnd)
            {
                _stalled.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return 0;
        }

        var count = (int)Math.Min(buffer.Length, _remaining);
        buffer.Span[..count].Fill((byte)' ');
        _remaining -= count;
        return count;
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void Flush()
    {
        // Nothing is buffered.
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }
}

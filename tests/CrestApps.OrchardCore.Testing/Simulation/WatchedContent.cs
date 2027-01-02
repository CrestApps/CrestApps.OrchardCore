using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// The content of an answer, passed on as it comes, that tells which model it names and when reading it fails.
/// </summary>
internal sealed partial class WatchedContent : HttpContent
{
    private readonly HttpContent _content;
    private readonly Action<string> _onModel;
    private readonly Action<string> _onFailure;

    /// <summary>
    /// Initializes a new instance of the <see cref="WatchedContent"/> class.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <param name="onModel">What is told the model the content names.</param>
    /// <param name="onFailure">What is told when it breaks off.</param>
    public WatchedContent(HttpContent content, Action<string> onModel, Action<string> onFailure)
    {
        _content = content;
        _onModel = onModel;
        _onFailure = onFailure;

        foreach (var (name, values) in content.Headers.NonValidated)
        {
            Headers.TryAddWithoutValidation(name, values);
        }
    }

    /// <inheritdoc/>
    protected override Task<Stream> CreateContentReadStreamAsync()
        => CreateContentReadStreamAsync(CancellationToken.None);

    /// <inheritdoc/>
    protected override async Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken)
        => new WatchedStream(await _content.ReadAsStreamAsync(cancellationToken), _onModel, _onFailure);

    /// <inheritdoc/>
    protected override Stream CreateContentReadStream(CancellationToken cancellationToken)
        => new WatchedStream(_content.ReadAsStream(cancellationToken), _onModel, _onFailure);

    /// <inheritdoc/>
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext context)
        => SerializeToStreamAsync(stream, context, CancellationToken.None);

    /// <inheritdoc/>
    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext context, CancellationToken cancellationToken)
    {
        await using var source = await CreateContentReadStreamAsync(cancellationToken);
        await source.CopyToAsync(stream, cancellationToken);
    }

    /// <inheritdoc/>
    protected override void SerializeToStream(Stream stream, TransportContext context, CancellationToken cancellationToken)
    {
        using var source = CreateContentReadStream(cancellationToken);
        source.CopyTo(stream);
    }

    /// <inheritdoc/>
    protected override bool TryComputeLength(out long length)
    {
        length = _content.Headers.ContentLength ?? 0;

        return _content.Headers.ContentLength is not null;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _content.Dispose();
        }

        base.Dispose(disposing);
    }

    // A quote inside a text is escaped, so a text that speaks of a model is not taken for it. A stream can begin with an empty one.
    [GeneratedRegex("(?<!\\\\)\"model\"\\s*:\\s*\"(?<model>[^\"\\\\]+)\"")]
    private static partial Regex NamedModel();

    private sealed class WatchedStream(Stream stream, Action<string> onModel, Action<string> onFailure) : Stream
    {
        private const int LongestStart = 1024 * 1024;

        private StringBuilder _start = new();

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            try
            {
                var read = stream.Read(buffer, offset, count);
                FindModel(buffer.AsSpan(offset, read));

                return read;
            }
            catch (Exception exception) when (exception is IOException or HttpRequestException or OperationCanceledException)
            {
                onFailure(exception.Message);

                throw;
            }
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            try
            {
                var read = await stream.ReadAsync(buffer, cancellationToken);
                FindModel(buffer.Span.Slice(0, read));

                return read;
            }
            catch (Exception exception) when (exception is IOException or HttpRequestException or OperationCanceledException)
            {
                onFailure(exception.Message);

                throw;
            }
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
            => throw new NotSupportedException();

        public override void SetLength(long value)
            => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
            => throw new NotSupportedException();

        private void FindModel(ReadOnlySpan<byte> read)
        {
            if (_start is null)
            {
                return;
            }

            // The name of a model is ASCII, whatever is around it.
            _start.Append(Encoding.Latin1.GetString(read));

            if (NamedModel().Match(_start.ToString()) is { Success: true } match)
            {
                onModel(match.Groups["model"].Value);
                _start = null;
            }
            else if (_start.Length > LongestStart)
            {
                _start = null;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                stream.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

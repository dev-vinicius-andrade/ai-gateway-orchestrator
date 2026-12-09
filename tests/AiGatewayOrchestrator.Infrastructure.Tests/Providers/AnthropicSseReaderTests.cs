using System.Text;
using AiGatewayOrchestrator.Application.Exceptions;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Infrastructure.Providers;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Providers;

public sealed class AnthropicSseReaderTests
{
    private static async Task<List<ServerSentEvent>> ReadAllAsync(string wire)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(wire));
        var events = new List<ServerSentEvent>();
        await foreach (var sseEvent in AnthropicSseReader.ReadAsync(stream))
            events.Add(sseEvent);

        return events;
    }

    [Fact]
    public async Task ReadAsync_ParsesEventNameAndData()
    {
        var events = await ReadAllAsync(
            "event: message_start\ndata: {\"type\":\"message_start\"}\n\n" +
            "event: ping\ndata: {\"type\":\"ping\"}\n\n");

        Assert.Equal(
            [new ServerSentEvent("message_start", "{\"type\":\"message_start\"}"), new ServerSentEvent("ping", "{\"type\":\"ping\"}")],
            events);
    }

    [Fact]
    public async Task ReadAsync_JoinsMultiLineDataWithNewlines()
    {
        var events = await ReadAllAsync("event: content_block_delta\ndata: {\"a\":1,\ndata: \"b\":2}\n\n");

        Assert.Equal("{\"a\":1,\n\"b\":2}", Assert.Single(events).Data);
    }

    [Fact]
    public async Task ReadAsync_IgnoresCommentsAndUnknownFields()
    {
        var events = await ReadAllAsync(": keep-alive\n\nid: 7\nretry: 100\n: comment inside\nevent: ping\ndata: {}\n\n");

        Assert.Equal(new ServerSentEvent("ping", "{}"), Assert.Single(events));
    }

    [Fact]
    public async Task ReadAsync_HandlesCrlfLineEndings()
    {
        var events = await ReadAllAsync("event: ping\r\ndata: {}\r\n\r\nevent: message_stop\r\ndata: {\"type\":\"message_stop\"}\r\n\r\n");

        Assert.Equal(["ping", "message_stop"], events.Select(sseEvent => sseEvent.Event));
        Assert.Equal("{\"type\":\"message_stop\"}", events[1].Data);
    }

    [Fact]
    public async Task ReadAsync_EventWithoutName_DefaultsToMessage()
    {
        var events = await ReadAllAsync("data: {\"type\":\"ping\"}\n\n");

        Assert.Equal("message", Assert.Single(events).Event);
    }

    [Fact]
    public async Task ReadAsync_BrokenConnection_SurfacesAsStreamInterrupted()
    {
        var content = new StreamContent(new DroppingStream(Encoding.UTF8.GetBytes("event: ping\ndata: {}\n\n")));
        var events = new List<ServerSentEvent>();

        var exception = await Assert.ThrowsAsync<UpstreamStreamInterruptedException>(async () =>
        {
            await foreach (var sseEvent in AnthropicSseReader.ReadAsync(content))
                events.Add(sseEvent);
        });

        Assert.Single(events);
        Assert.Equal("connection lost (IOException)", exception.Message);
        Assert.DoesNotContain("secret.internal", exception.Message);
    }

    [Fact]
    public async Task ReadAsync_Cancelled_StaysOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        var content = new StreamContent(new DroppingStream(Encoding.UTF8.GetBytes("event: ping\ndata: {}\n\n"), cancelOnDrop: cancellation));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in AnthropicSseReader.ReadAsync(content, cancellation.Token))
            {
            }
        });
    }

    /// <summary>Serves the given bytes, then fails like a dropped connection.</summary>
    internal sealed class DroppingStream(byte[] prefix, CancellationTokenSource? cancelOnDrop = null) : Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _position; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_position >= prefix.Length)
            {
                cancelOnDrop?.Cancel();
                throw new IOException("The response ended prematurely: secret.internal");
            }

            var count = Math.Min(buffer.Length, prefix.Length - _position);
            prefix.AsSpan(_position, count).CopyTo(buffer.Span);
            _position += count;
            return ValueTask.FromResult(count);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

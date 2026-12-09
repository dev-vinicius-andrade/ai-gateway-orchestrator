using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using AiGatewayOrchestrator.Application.Exceptions;
using AiGatewayOrchestrator.Application.Models;

namespace AiGatewayOrchestrator.Infrastructure.Providers;

/// <summary>
/// Reads an Anthropic event stream with the BCL's spec-compliant SSE parser (multi-line
/// <c>data:</c> joined with newlines, blank-line terminated events, comments ignored, LF / CR /
/// CRLF line endings). A broken connection or unreadable stream surfaces as
/// <see cref="UpstreamStreamInterruptedException"/>; cancellation stays an
/// <see cref="OperationCanceledException"/> so the relay can tell its own timeouts and a
/// client disconnect apart from a gateway failure.
/// </summary>
internal static class AnthropicSseReader
{
    public static async IAsyncEnumerable<ServerSentEvent> ReadAsync(
        HttpContent content,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var stream = await OpenAsync(content, cancellationToken);
        await foreach (var sseEvent in ReadAsync(stream, cancellationToken))
            yield return sseEvent;
    }

    public static async IAsyncEnumerable<ServerSentEvent> ReadAsync(
        Stream stream,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var items = SseParser.Create(stream).EnumerateAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        while (await MoveNextAsync(items, cancellationToken))
            yield return new ServerSentEvent(items.Current.EventType, items.Current.Data);
    }

    private static async Task<Stream> OpenAsync(HttpContent content, CancellationToken cancellationToken)
    {
        try
        {
            return await content.ReadAsStreamAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw Interrupted(ex, cancellationToken);
        }
    }

    private static async Task<bool> MoveNextAsync(IAsyncEnumerator<SseItem<string>> items, CancellationToken cancellationToken)
    {
        try
        {
            return await items.MoveNextAsync();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw Interrupted(ex, cancellationToken);
        }
    }

    // A read aborted by our own cancellation may surface as an IOException: report it as
    // the cancellation it is. Exception messages are not kept (they may name hosts).
    private static Exception Interrupted(Exception exception, CancellationToken cancellationToken) =>
        cancellationToken.IsCancellationRequested
            ? new OperationCanceledException(cancellationToken)
            : new UpstreamStreamInterruptedException($"connection lost ({exception.GetType().Name})", exception);
}

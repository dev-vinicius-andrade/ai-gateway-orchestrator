using System.Text;

namespace AiGatewayOrchestrator.Application.Models;

/// <summary>
/// One server-sent event of the Anthropic Messages stream: the <c>event:</c> name and the
/// <c>data:</c> payload (a JSON document). Used both for events read from an upstream gateway
/// and for events written to the client.
/// </summary>
public sealed record ServerSentEvent(string Event, string Data)
{
    /// <summary>
    /// The event as it goes on the wire: one <c>data:</c> line per payload line, so a payload
    /// that arrived split over several lines is still delivered as one event, then a blank line.
    /// </summary>
    public string ToWireFormat()
    {
        var builder = new StringBuilder();
        builder.Append("event: ").Append(Event).Append('\n');

        foreach (var line in Data.Split('\n'))
            builder.Append("data: ").Append(line.TrimEnd('\r')).Append('\n');

        return builder.Append('\n').ToString();
    }
}

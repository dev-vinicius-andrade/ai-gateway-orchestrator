using System.Text.Json;
using System.Text.Json.Serialization;
using AiGatewayOrchestrator.Domain.Exceptions;

namespace AiGatewayOrchestrator.Domain.ValueObjects;

[JsonConverter(typeof(EffortLevelJsonConverter))]
public readonly record struct EffortLevel
{
    public string Value { get; }

    private EffortLevel(string value) => Value = value;

    public static readonly EffortLevel Low = new("low");
    public static readonly EffortLevel Medium = new("medium");
    public static readonly EffortLevel High = new("high");
    public static readonly EffortLevel Max = new("max");

    public static EffortLevel From(string value) => value switch
    {
        "low" => Low,
        "medium" => Medium,
        "high" => High,
        "max" => Max,
        _ => throw new InvalidEffortLevelException(value),
    };

    public override string ToString() => Value;
}

internal sealed class EffortLevelJsonConverter : JsonConverter<EffortLevel>
{
    public override EffortLevel Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        EffortLevel.From(reader.GetString()!);

    public override void Write(Utf8JsonWriter writer, EffortLevel value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}
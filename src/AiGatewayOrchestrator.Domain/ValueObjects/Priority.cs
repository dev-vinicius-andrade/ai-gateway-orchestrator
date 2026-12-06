using System.Text.Json;
using System.Text.Json.Serialization;
using AiGatewayOrchestrator.Domain.Exceptions;

namespace AiGatewayOrchestrator.Domain.ValueObjects;

[JsonConverter(typeof(PriorityJsonConverter))]
public readonly record struct Priority
{
    public int Value { get; }

    private Priority(int value) => Value = value;

    public static Priority From(int value)
    {
        if (value < 1)
            throw new InvalidPriorityException(value);

        return new Priority(value);
    }

    public override string ToString() => Value.ToString();
}

internal sealed class PriorityJsonConverter : JsonConverter<Priority>
{
    public override Priority Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Priority.From(reader.GetInt32());

    public override void Write(Utf8JsonWriter writer, Priority value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value.Value);
}
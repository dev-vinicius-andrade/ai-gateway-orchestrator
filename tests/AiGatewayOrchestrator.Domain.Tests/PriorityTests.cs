using System.Text.Json;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class PriorityTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(100)]
    public void From_ValidValue_ReturnsPriority(int value)
    {
        var priority = Priority.From(value);

        Assert.Equal(value, priority.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-100)]
    public void From_InvalidValue_ThrowsInvalidPriorityException(int value)
    {
        var ex = Assert.Throws<InvalidPriorityException>(() => Priority.From(value));

        Assert.Contains(value.ToString(), ex.Message);
    }

    [Fact]
    public void ToString_ReturnsValueAsString()
    {
        var priority = Priority.From(42);

        Assert.Equal("42", priority.ToString());
    }

    [Fact]
    public void JsonRoundTrip_PreservesPrimitiveFormat()
    {
        var priority = Priority.From(7);

        var json = JsonSerializer.Serialize(priority);
        var deserialized = JsonSerializer.Deserialize<Priority>(json);

        Assert.Equal("7", json);
        Assert.Equal(priority, deserialized);
    }

    [Fact]
    public void Equality_SameValue_AreEqual()
    {
        var a = Priority.From(3);
        var b = Priority.From(3);

        Assert.Equal(a, b);
    }

    [Fact]
    public void Equality_DifferentValue_AreNotEqual()
    {
        var a = Priority.From(3);
        var b = Priority.From(4);

        Assert.NotEqual(a, b);
    }
}
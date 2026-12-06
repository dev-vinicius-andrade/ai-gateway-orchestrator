using System.Text.Json;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class EffortLevelTests
{
    [Theory]
    [InlineData("low")]
    [InlineData("medium")]
    [InlineData("high")]
    [InlineData("max")]
    public void From_ValidValue_ReturnsEffortLevel(string value)
    {
        var effort = EffortLevel.From(value);

        Assert.Equal(value, effort.Value);
    }

    [Theory]
    [InlineData("Low")]
    [InlineData("MEDIUM")]
    [InlineData("unknown")]
    [InlineData("")]
    public void From_InvalidValue_ThrowsInvalidEffortLevelException(string value)
    {
        var ex = Assert.Throws<InvalidEffortLevelException>(() => EffortLevel.From(value));

        Assert.Contains(value, ex.Message);
    }

    [Fact]
    public void StaticInstances_HaveCorrectValues()
    {
        Assert.Equal("low", EffortLevel.Low.Value);
        Assert.Equal("medium", EffortLevel.Medium.Value);
        Assert.Equal("high", EffortLevel.High.Value);
        Assert.Equal("max", EffortLevel.Max.Value);
    }

    [Fact]
    public void ToString_ReturnsValue()
    {
        Assert.Equal("high", EffortLevel.High.ToString());
    }

    [Theory]
    [InlineData("low")]
    [InlineData("medium")]
    [InlineData("high")]
    [InlineData("max")]
    public void JsonRoundTrip_PreservesPrimitiveFormat(string value)
    {
        var effort = EffortLevel.From(value);

        var json = JsonSerializer.Serialize(effort);
        var deserialized = JsonSerializer.Deserialize<EffortLevel>(json);

        Assert.Equal($"\"{value}\"", json);
        Assert.Equal(effort, deserialized);
    }

    [Fact]
    public void Equality_SameValue_AreEqual()
    {
        var a = EffortLevel.From("low");
        var b = EffortLevel.Low;

        Assert.Equal(a, b);
    }

    [Fact]
    public void Equality_DifferentValue_AreNotEqual()
    {
        Assert.NotEqual(EffortLevel.Low, EffortLevel.High);
    }
}
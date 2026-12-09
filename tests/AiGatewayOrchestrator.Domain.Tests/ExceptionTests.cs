using AiGatewayOrchestrator.Domain.Exceptions;
using Xunit;

namespace AiGatewayOrchestrator.Domain.Tests;

public sealed class ExceptionTests
{
    [Fact]
    public void GatewayNotFoundException_ContainsId()
    {
        var id = Guid.NewGuid();
        var ex = new GatewayNotFoundException(id);

        Assert.Contains(id.ToString(), ex.Message);
        Assert.IsAssignableFrom<DomainException>(ex);
    }

    [Fact]
    public void InvalidPriorityException_ContainsValue()
    {
        var ex = new InvalidPriorityException(-5);

        Assert.Contains("-5", ex.Message);
        Assert.Contains(">= 1", ex.Message);
        Assert.IsAssignableFrom<DomainException>(ex);
    }

    [Fact]
    public void InvalidEffortLevelException_ContainsValue()
    {
        var ex = new InvalidEffortLevelException("ultra");

        Assert.Contains("ultra", ex.Message);
        Assert.IsAssignableFrom<DomainException>(ex);
    }

    [Fact]
    public void NoGatewayProviderFoundException_ContainsProviderType()
    {
        var ex = new NoGatewayProviderFoundException("anthropic");

        Assert.Contains("anthropic", ex.Message);
        Assert.IsAssignableFrom<DomainException>(ex);
    }

    [Fact]
    public void AllGatewaysFailedException_ContainsFailures()
    {
        var failures = new List<string> { "error1", "error2" };
        var ex = new AllGatewaysFailedException(failures);

        Assert.Equal("All gateway providers failed.", ex.Message);
        Assert.Equal(2, ex.Failures.Count);
        Assert.IsAssignableFrom<DomainException>(ex);
    }

    [Fact]
    public void NoGatewaysConfiguredException_IsDomainException()
    {
        var ex = new NoGatewaysConfiguredException();

        Assert.Contains("No gateway configurations", ex.Message);
        Assert.IsAssignableFrom<DomainException>(ex);
    }

    [Fact]
    public void InvalidPromptException_CarriesReason()
    {
        var ex = new InvalidPromptException("bad conversation");

        Assert.Equal("bad conversation", ex.Message);
        Assert.IsAssignableFrom<DomainException>(ex);
    }
}
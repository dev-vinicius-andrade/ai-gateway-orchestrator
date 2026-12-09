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
    public void NoGatewayProviderFoundException_WithSupportedTypes_ListsThem()
    {
        var ex = new NoGatewayProviderFoundException("typo", ["anthropic-subscription", "api-key"]);

        Assert.Contains("'typo'", ex.Message);
        Assert.Contains("anthropic-subscription, api-key", ex.Message);
    }

    [Fact]
    public void InvalidGatewayConfigurationException_IsDomainException()
    {
        var ex = InvalidGatewayConfigurationException.TooLong("name", 256);

        Assert.Contains("256", ex.Message);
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

    [Fact]
    public void GatewayProviderException_CarriesStatusCodeAndTimeoutFlag()
    {
        var inner = new InvalidOperationException("inner");
        var ex = new TestGatewayProviderException("gateway returned 401", System.Net.HttpStatusCode.Unauthorized, isTimeout: false, inner);

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.False(ex.IsTimeout);
        Assert.Same(inner, ex.InnerException);
        Assert.IsAssignableFrom<DomainException>(ex);
    }

    [Fact]
    public void GatewayProviderException_DefaultsToNoStatusAndNoTimeout()
    {
        var ex = new TestGatewayProviderException("missing credential");

        Assert.Null(ex.StatusCode);
        Assert.False(ex.IsTimeout);
    }

    private sealed class TestGatewayProviderException(
        string message,
        System.Net.HttpStatusCode? statusCode = null,
        bool isTimeout = false,
        Exception? innerException = null) : GatewayProviderException(message, statusCode, isTimeout, innerException);
}

using AiGatewayOrchestrator.Application.DTOs;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Domain.Exceptions;
using AiGatewayOrchestrator.Domain.Records;
using NSubstitute;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services;

public sealed class PromptApplicationServiceTests
{
    private static readonly Guid HistoryEntryId = Guid.Parse("0193a1b2-0000-7000-8000-000000000001");

    private readonly IRoutingEngine _routingEngine = Substitute.For<IRoutingEngine>();

    private PromptApplicationService CreateSut() => new(_routingEngine);

    private static SendPromptRequest CreateRequest(params PromptMessageRequest?[] messages) =>
        new() { Messages = [.. messages] };

    [Fact]
    public async Task SendAsync_RoutesConversationAndMapsResponse()
    {
        GatewayPrompt? routed = null;
        _routingEngine.RouteAsync(Arg.Do<GatewayPrompt>(prompt => routed = prompt), Arg.Any<CancellationToken>())
            .Returns(new RoutingResult(new GatewayResponse("answer", "model-x", 42), "Backup", 2, HistoryEntryId));
        var request = CreateRequest(
            new PromptMessageRequest { Role = "system", Content = "be brief" },
            new PromptMessageRequest { Role = "user", Content = "question" });

        var response = await CreateSut().SendAsync(request);

        Assert.Equal("answer", response.Content);
        Assert.Equal("model-x", response.ModelUsed);
        Assert.Equal(42, response.TokensUsed);
        Assert.Equal("Backup", response.ServedByGatewayName);
        Assert.Equal(2, response.Attempts);
        Assert.Equal(HistoryEntryId, response.HistoryEntryId);
        Assert.NotNull(routed);
        Assert.Equal("question", routed.Content);
        Assert.Equal([new ChatMessage("system", "be brief"), new ChatMessage("user", "question")], routed.Messages);
    }

    [Fact]
    public async Task SendAsync_ForwardsCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        _routingEngine.RouteAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .Returns(new RoutingResult(new GatewayResponse("answer", "model-x", 1), "Primary", 1, HistoryEntryId));

        await CreateSut().SendAsync(CreateRequest(new PromptMessageRequest { Role = "user", Content = "hi" }), cts.Token);

        await _routingEngine.Received(1).RouteAsync(Arg.Any<GatewayPrompt>(), cts.Token);
    }

    [Fact]
    public async Task SendAsync_HistoryNotRecorded_MapsNullHistoryEntryId()
    {
        _routingEngine.RouteAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .Returns(new RoutingResult(new GatewayResponse("answer", "model-x", 1), "Primary", 1, HistoryEntryId: null));

        var response = await CreateSut().SendAsync(CreateRequest(new PromptMessageRequest { Role = "user", Content = "hi" }));

        Assert.Null(response.HistoryEntryId);
    }

    [Fact]
    public async Task SendAsync_NullMessages_ThrowsInvalidPromptWithoutRouting()
    {
        await Assert.ThrowsAsync<InvalidPromptException>(() => CreateSut().SendAsync(new SendPromptRequest()));

        await _routingEngine.DidNotReceiveWithAnyArgs().RouteAsync(default!, default);
    }

    [Fact]
    public async Task SendAsync_NullMessageItem_ThrowsInvalidPrompt()
    {
        await Assert.ThrowsAsync<InvalidPromptException>(() => CreateSut().SendAsync(CreateRequest((PromptMessageRequest?)null)));
    }
}

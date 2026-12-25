using AiGatewayOrchestrator.Application.Services.Relay;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Xunit;

namespace AiGatewayOrchestrator.Application.Tests.Services.Relay;

public sealed class ModelFailoverPolicyTests
{
    [Theory]
    [InlineData(403, null, nameof(FailoverStep.NextModel))]
    [InlineData(404, null, nameof(FailoverStep.NextModel))]
    [InlineData(429, null, nameof(FailoverStep.NextModel))]
    [InlineData(529, null, nameof(FailoverStep.NextModel))]
    [InlineData(400, """{"error":{"message":"unknown model"}}""", nameof(FailoverStep.NextModel))]
    [InlineData(400, "Model not found", nameof(FailoverStep.NextModel))]
    [InlineData(400, "MODEL_NOT_AVAILABLE", nameof(FailoverStep.NextModel))]
    [InlineData(400, """{"error":{"message":"max_tokens: too large"}}""", nameof(FailoverStep.RejectRequest))]
    [InlineData(400, null, nameof(FailoverStep.RejectRequest))]
    [InlineData(413, null, nameof(FailoverStep.RejectRequest))]
    [InlineData(413, "model context too large", nameof(FailoverStep.RejectRequest))]
    [InlineData(401, "invalid model token", nameof(FailoverStep.NextGateway))]
    [InlineData(408, null, nameof(FailoverStep.NextGateway))]
    [InlineData(409, null, nameof(FailoverStep.NextGateway))]
    [InlineData(500, "model crashed", nameof(FailoverStep.NextGateway))]
    [InlineData(502, null, nameof(FailoverStep.NextGateway))]
    [InlineData(503, null, nameof(FailoverStep.NextGateway))]
    [InlineData(null, "could not be reached for model x", nameof(FailoverStep.NextGateway))]
    [InlineData(null, null, nameof(FailoverStep.NextGateway))]
    public void Classify_FollowsTheFailoverTable(int? statusCode, string? detail, string expected) =>
        Assert.Equal(Enum.Parse<FailoverStep>(expected), ModelFailoverPolicy.Classify(statusCode, detail));

    [Theory]
    [InlineData(400, "plain bad request", nameof(FailoverStep.NextGateway))]
    [InlineData(413, null, nameof(FailoverStep.NextGateway))]
    [InlineData(400, "unknown model", nameof(FailoverStep.NextModel))]
    [InlineData(404, null, nameof(FailoverStep.NextModel))]
    [InlineData(401, null, nameof(FailoverStep.NextGateway))]
    [InlineData(null, null, nameof(FailoverStep.NextGateway))]
    public void ClassifyFailover_NeverRejectsTheRequest(int? statusCode, string? detail, string expected) =>
        Assert.Equal(Enum.Parse<FailoverStep>(expected), ModelFailoverPolicy.ClassifyFailover(statusCode, detail));

    [Theory]
    [InlineData(nameof(FailoverStep.NextModel), false, false)]
    [InlineData(nameof(FailoverStep.NextModel), true, true)]
    [InlineData(nameof(FailoverStep.NextGateway), false, true)]
    [InlineData(nameof(FailoverStep.NextGateway), true, true)]
    [InlineData(nameof(FailoverStep.RejectRequest), false, false)]
    [InlineData(nameof(FailoverStep.RejectRequest), true, false)]
    public void CountsAgainstGateway_OnlyOnTheLastModelForModelLevelFailures(string step, bool isLastModel, bool expected) =>
        Assert.Equal(expected, ModelFailoverPolicy.CountsAgainstGateway(Enum.Parse<FailoverStep>(step), isLastModel));

    [Fact]
    public void GatewayModelCandidate_ListsThePrimaryThenTheFallbacks_MarkingTheLast()
    {
        var gateway = GatewayConfiguration.Create(
            "G", "anthropic-subscription", Priority.From(1), "a", EffortLevel.Medium, false, new Dictionary<string, string>(), fallbackModelIds: ["b", "c"]);

        var candidates = GatewayModelCandidate.ListFor(gateway);

        Assert.Equal(["a", "b", "c"], candidates.Select(candidate => candidate.ModelId));
        Assert.Equal([false, false, true], candidates.Select(candidate => candidate.IsLastModel));
        Assert.All(candidates, candidate => Assert.Same(gateway, candidate.Gateway));
        Assert.Equal("G (b)", candidates[1].Label);
    }

    [Fact]
    public void GatewayModelCandidate_WithoutFallbacks_IsOneLastCandidateLabelledByTheGatewayName()
    {
        var gateway = GatewayConfiguration.Create(
            "G", "anthropic-subscription", Priority.From(1), "a", EffortLevel.Medium, false, new Dictionary<string, string>());

        var candidate = Assert.Single(GatewayModelCandidate.ListFor(gateway));

        Assert.True(candidate.IsLastModel);
        Assert.Equal("G", candidate.Label);
    }

    [Fact]
    public void GatewayModelCandidate_WithAMatchingMapping_PutsTheMappedModelFirst_AndNamesEveryModel()
    {
        var gateway = GatewayConfiguration.Create(
            "G", "anthropic-subscription", Priority.From(1), "a", EffortLevel.Medium, false, new Dictionary<string, string>(),
            modelMappings: [new("haiku", "small")]);

        var candidates = GatewayModelCandidate.ListFor(gateway, "claude-haiku-4-5");

        Assert.Equal(["G (small)", "G (a)"], candidates.Select(candidate => candidate.Label));
        Assert.Equal([true, false], candidates.Select(candidate => candidate.IsMapped));
        Assert.Equal([false, true], candidates.Select(candidate => candidate.IsLastModel));
        Assert.Equal("G", Assert.Single(GatewayModelCandidate.ListFor(gateway)).Label);
    }
}

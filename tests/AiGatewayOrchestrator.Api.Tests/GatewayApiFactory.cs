using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.Interfaces;
using AiGatewayOrchestrator.Domain.Records;
using AiGatewayOrchestrator.Domain.ValueObjects;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>
/// Hosts the real API pipeline with the configuration repository, every gateway provider
/// and the summarization client replaced by substitutes, so no database or network is
/// touched. Register providers and configurations before the first CreateClient call.
/// </summary>
public sealed class GatewayApiFactory : WebApplicationFactory<Program>
{
    private readonly List<IGatewayProvider> _providers = [];

    public IGatewayConfigurationRepository Repository { get; } = Substitute.For<IGatewayConfigurationRepository>();

    public ITextSummarizationClient SummarizationClient { get; } = Substitute.For<ITextSummarizationClient>();

    public IGatewayProvider AddProvider(string providerType)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.CanHandle(providerType).Returns(true);
        _providers.Add(provider);
        return provider;
    }

    public void UseConfigurations(params GatewayConfiguration[] configurations) =>
        Repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(configurations);

    public static GatewayConfiguration CreateConfiguration(
        string providerType,
        int priority,
        string modelId,
        IReadOnlyDictionary<string, string> credentials) =>
        GatewayConfiguration.Create(
            $"config-{providerType}",
            providerType,
            Priority.From(priority),
            modelId,
            EffortLevel.High,
            ultraMode: false,
            credentials);

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(ReplaceExternalDependencies);

    private void ReplaceExternalDependencies(IServiceCollection services)
    {
        services.RemoveAll<IGatewayConfigurationRepository>();
        services.RemoveAll<IGatewayProvider>();
        services.RemoveAll<ITextSummarizationClient>();

        services.AddSingleton(Repository);
        services.AddSingleton(SummarizationClient);
        _providers.ForEach(provider => services.AddSingleton(provider));
    }
}

internal static class GatewayProviderSubstituteExtensions
{
    public static void RespondsWith(this IGatewayProvider provider, Func<GatewayPrompt, GatewayResponse> respond) =>
        provider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => respond(callInfo.ArgAt<GatewayPrompt>(0)));
}

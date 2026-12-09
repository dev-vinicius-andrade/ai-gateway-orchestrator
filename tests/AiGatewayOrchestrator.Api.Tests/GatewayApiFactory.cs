using AiGatewayOrchestrator.Api.Authentication;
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
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace AiGatewayOrchestrator.Api.Tests;

/// <summary>
/// Hosts the real API pipeline with the configuration repository, every gateway provider
/// and the summarization client replaced by substitutes and the routing history store by
/// <see cref="InMemoryRoutingHistoryStore"/> (<see cref="History"/>), so no database or network is
/// touched (startup migrations are switched off). Register providers and configurations
/// before the first CreateClient call. Pass <c>apiKey: null</c> to start without
/// <c>Auth:ApiKey</c>; <paramref name="settings"/> override any configuration key last.
/// Every log entry the host writes is captured in <see cref="Logs"/>.
/// </summary>
public sealed class GatewayApiFactory(
    string? apiKey = GatewayApiFactory.TestApiKey,
    string environment = "Development",
    IReadOnlyDictionary<string, string>? settings = null) : WebApplicationFactory<Program>
{
    public const string TestApiKey = "test-api-key-0123456789";
    public const string ApiKeyHeader = "X-Api-Key";

    private readonly List<IGatewayProvider> _providers = [];

    public IGatewayConfigurationRepository Repository { get; } = Substitute.For<IGatewayConfigurationRepository>();

    public ITextSummarizationClient SummarizationClient { get; } = Substitute.For<ITextSummarizationClient>();

    public InMemoryRoutingHistoryStore History { get; } = new();

    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>
    /// When set, every HttpClient the host creates (including the real Anthropic Messages
    /// upstream, which is not replaced) sends through this handler instead of the network.
    /// </summary>
    public HttpMessageHandler? UpstreamHandler { get; set; }

    public IGatewayProvider AddProvider(string providerType)
    {
        var provider = Substitute.For<IGatewayProvider>();
        provider.ProviderType.Returns(providerType);
        provider.CanHandle(providerType).Returns(true);
        _providers.Add(provider);
        return provider;
    }

    public void UseConfigurations(params GatewayConfiguration[] configurations) =>
        Repository.GetAllOrderedByPriorityAsync(Arg.Any<CancellationToken>())
            .Returns(configurations);

    /// <summary>Creates a client that sends the configured API key on every request.</summary>
    public HttpClient CreateAuthenticatedClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(ApiKeyHeader, apiKey ?? throw new InvalidOperationException("This factory has no API key configured."));
        return client;
    }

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

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("Database:MigrateOnStartup", "false");
        builder.UseSetting(AuthOptions.ApiKeyPath, apiKey ?? "");
        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
            builder.UseSetting(key, value);
        builder.ConfigureLogging(logging => logging
            .AddProvider(Logs)
            .AddFilter<CapturingLoggerProvider>(category: null, LogLevel.Trace));
        builder.ConfigureTestServices(ReplaceExternalDependencies);
    }

    private void ReplaceExternalDependencies(IServiceCollection services)
    {
        services.RemoveAll<IGatewayConfigurationRepository>();
        services.RemoveAll<IGatewayProvider>();
        services.RemoveAll<ITextSummarizationClient>();
        services.RemoveAll<IRoutingHistoryStore>();

        services.AddSingleton(Repository);
        services.AddSingleton(SummarizationClient);
        services.AddSingleton<IRoutingHistoryStore>(History);
        _providers.ForEach(provider => services.AddSingleton(provider));
        if (UpstreamHandler is { } handler)
            services.ConfigureAll<HttpClientFactoryOptions>(options =>
                options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = handler));
    }
}

internal static class GatewayProviderSubstituteExtensions
{
    public static void RespondsWith(this IGatewayProvider provider, Func<GatewayPrompt, GatewayResponse> respond) =>
        provider.SendPromptAsync(Arg.Any<GatewayPrompt>(), Arg.Any<CancellationToken>())
            .Returns(callInfo => respond(callInfo.ArgAt<GatewayPrompt>(0)));
}

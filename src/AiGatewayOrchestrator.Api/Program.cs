using AiGatewayOrchestrator.Api.Authentication;
using AiGatewayOrchestrator.Api.ExceptionHandling;
using AiGatewayOrchestrator.Api.Startup;
using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Application.Services.Health;
using AiGatewayOrchestrator.Application.Services.Sessions;
using AiGatewayOrchestrator.Application.Services.Usage;
using AiGatewayOrchestrator.Infrastructure;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.AddGatewayAuthentication();
builder.AddTrustedForwardedHeaders();
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddOptions<GatewaysOptions>()
    .Bind(builder.Configuration.GetSection(GatewaysOptions.SectionName))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<GatewaysOptions>, GatewaysOptionsValidator>();
builder.Services.AddScoped<IProviderTypePolicy, ProviderTypePolicy>();
builder.Services.AddScoped<IGatewayConfigurationApplicationService, GatewayConfigurationApplicationService>();
builder.Services.AddScoped<IRoutingEngine, RoutingEngine>();
builder.Services.AddOptions<ModelCatalogOptions>()
    .Bind(builder.Configuration.GetSection(ModelCatalogOptions.SectionName))
    .Validate(
        options => options.IsValid(),
        $"{ModelCatalogOptions.SectionName}:GatewayTimeout must be positive and CacheDuration must not be negative.")
    .ValidateOnStart();
builder.Services.AddSingleton<IModelCatalogCache, ModelCatalogCache>();
builder.Services.AddScoped<IModelCatalogService, ModelCatalogService>();
builder.Services.AddScoped<IContextSummarizer, ContextSummarizer>();
builder.Services.AddScoped<IGatewayRoutingStatusService, GatewayRoutingStatusService>();
builder.Services.AddScoped<IGatewayCompatibilityService, GatewayCompatibilityService>();
builder.Services.AddScoped<IPromptApplicationService, PromptApplicationService>();
builder.Services.AddScoped<IRoutingHistoryService, RoutingHistoryService>();
builder.Services.AddSingleton<ISetupCodeService, SetupCodeService>();
builder.Services.AddScoped<ISetupApplicationService, SetupApplicationService>();
builder.Services.AddScoped<IAdminAuthApplicationService, AdminAuthApplicationService>();
builder.Services.AddScoped<IApiKeyApplicationService, ApiKeyApplicationService>();
builder.Services.AddScoped<IAnthropicMessagesRelay, AnthropicMessagesRelay>();
builder.Services.AddOptions<MessagesRelayOptions>()
    .Bind(builder.Configuration.GetSection(MessagesRelayOptions.SectionName))
    .Validate(
        options => options.IsValid(),
        $"{MessagesRelayOptions.SectionName}:FirstEventTimeoutSeconds, StreamIdleTimeoutSeconds and CompleteReplyTimeoutSeconds must be at least 1, RetryDelays a comma-separated list of positive TimeSpans (or empty), StreamMaxRetryDuration and NonStreamMaxRetryDuration not negative.")
    .ValidateOnStart();
builder.Services.AddOptions<GatewayHealthOptions>()
    .Bind(builder.Configuration.GetSection(GatewayHealthOptions.SectionName))
    .Validate(
        options => options.IsValid(),
        $"{GatewayHealthOptions.SectionName}: FailureThreshold and NewSessionAfter502 must be at least 1, Cooldowns a non-empty comma-separated list of positive TimeSpans, TripResetAfter not negative.")
    .ValidateOnStart();
builder.Services.AddSingleton<GatewayHealthLocks>();
builder.Services.AddScoped<IGatewayHealthTracker, GatewayHealthTracker>();
builder.Services.AddOptions<SessionsOptions>()
    .Bind(builder.Configuration.GetSection(SessionsOptions.SectionName))
    .Validate(options => options.IsValid(), $"{SessionsOptions.SectionName}:RetentionDays must be at least 1.")
    .ValidateOnStart();
builder.Services.AddSingleton<RelayEventChannel>();
builder.Services.AddSingleton<IRelayEventRecorder>(sp => sp.GetRequiredService<RelayEventChannel>());
builder.Services.AddScoped<ISessionTimelineService, SessionTimelineService>();
builder.Services.AddSingleton<GatewayUsageChannel>();
builder.Services.AddSingleton<IGatewayUsageRecorder>(sp => sp.GetRequiredService<GatewayUsageChannel>());
builder.Services.AddScoped<IUsageService, UsageService>();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddExceptionHandler<CredentialsUnreadableExceptionHandler>();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddProblemDetails();

var app = builder.Build();

await app.ApplyDatabaseMigrationsIfEnabledAsync();
await app.PrepareAdminSetupAsync();
app.WarnWhenLegacyApiKeyConfigured();

app.UseForwardedHeaders();
app.UseExceptionHandler();
// Body-less error responses (unmatched route, 405, ...) get a ProblemDetails body; responses
// that already carry one (e.g. the 401 challenge) are left untouched.
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/healthz").AllowAnonymous();
app.MapControllers();
if (app.Environment.IsDevelopment())
    app.MapOpenApi();

await app.RunAsync();

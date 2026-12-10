using AiGatewayOrchestrator.Api.Authentication;
using AiGatewayOrchestrator.Api.ExceptionHandling;
using AiGatewayOrchestrator.Api.Startup;
using AiGatewayOrchestrator.Application.Configuration;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Infrastructure;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.AddGatewayAuthentication();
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
        $"{MessagesRelayOptions.SectionName}:FirstEventTimeoutSeconds, StreamIdleTimeoutSeconds and CompleteReplyTimeoutSeconds must be at least 1.")
    .ValidateOnStart();
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddExceptionHandler<CredentialsUnreadableExceptionHandler>();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddProblemDetails();

var app = builder.Build();

await app.ApplyDatabaseMigrationsIfEnabledAsync();
await app.PrepareAdminSetupAsync();
app.WarnWhenLegacyApiKeyConfigured();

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

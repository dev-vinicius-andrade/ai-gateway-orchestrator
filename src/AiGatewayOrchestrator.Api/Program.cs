using AiGatewayOrchestrator.Api.ExceptionHandling;
using AiGatewayOrchestrator.Application.Interfaces;
using AiGatewayOrchestrator.Application.Services;
using AiGatewayOrchestrator.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddScoped<IGatewayConfigurationApplicationService, GatewayConfigurationApplicationService>();
builder.Services.AddScoped<IRoutingEngine, RoutingEngine>();
builder.Services.AddScoped<IContextSummarizer, ContextSummarizer>();
builder.Services.AddScoped<IGatewayRoutingStatusService, GatewayRoutingStatusService>();
builder.Services.AddScoped<IPromptApplicationService, PromptApplicationService>();

builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseExceptionHandler();
app.MapControllers();
app.MapOpenApi();

app.Run();
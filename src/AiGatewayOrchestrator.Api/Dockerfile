FROM mcr.microsoft.com/dotnet/sdk:11.0-alpine AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY src/AiGatewayOrchestrator.Domain/AiGatewayOrchestrator.Domain.csproj src/AiGatewayOrchestrator.Domain/
COPY src/AiGatewayOrchestrator.Application/AiGatewayOrchestrator.Application.csproj src/AiGatewayOrchestrator.Application/
COPY src/AiGatewayOrchestrator.Infrastructure/AiGatewayOrchestrator.Infrastructure.csproj src/AiGatewayOrchestrator.Infrastructure/
COPY src/AiGatewayOrchestrator.Api/AiGatewayOrchestrator.Api.csproj src/AiGatewayOrchestrator.Api/
RUN dotnet restore src/AiGatewayOrchestrator.Api/AiGatewayOrchestrator.Api.csproj

COPY src/ src/
RUN dotnet publish src/AiGatewayOrchestrator.Api/AiGatewayOrchestrator.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0-alpine AS runtime
# The official Claude Code CLI tests anthropic-subscription gateways on the Compatibility page
# (Anthropic accepts a subscription token only from Claude Code). Build with
# --build-arg INSTALL_CLAUDE_CODE=false to leave it out; the plain HTTP checks are used then.
ARG INSTALL_CLAUDE_CODE=true
ARG CLAUDE_CODE_VERSION=2.1.353
ENV USE_BUILTIN_RIPGREP=0
RUN if [ "$INSTALL_CLAUDE_CODE" = "true" ]; then \
      apk add --no-cache nodejs npm libgcc libstdc++ ripgrep \
      && npm install -g --omit=dev "@anthropic-ai/claude-code@${CLAUDE_CODE_VERSION}" \
      && npm cache clean --force \
      && claude --version; \
    fi
WORKDIR /app
EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "AiGatewayOrchestrator.Api.dll"]

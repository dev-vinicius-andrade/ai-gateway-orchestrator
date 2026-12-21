using System.Net;
using AiGatewayOrchestrator.Application.Models;
using AiGatewayOrchestrator.Domain.Entities;
using AiGatewayOrchestrator.Domain.ValueObjects;
using AiGatewayOrchestrator.Infrastructure.Compatibility;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Tests.Compatibility;

public sealed class ClaudeCodeCliCompatibilityProbeTests
{
    private const string Token = "sk-ant-oat01-stored-secret-token-0123456789";

    private readonly CountingHandler _handler = new();
    private readonly FakeCliRunner _cli = new();

    private ClaudeCodeCliCompatibilityProbe CreateSut(bool useCli = true)
    {
        var compatibility = Options.Create(new GatewayCompatibilityOptions { UseClaudeCodeCli = useCli, ClaudeCodeCliTimeout = TimeSpan.FromSeconds(42) });
        var http = new HttpGatewayCompatibilityProbe(
            new HttpClient(_handler) { Timeout = Timeout.InfiniteTimeSpan },
            Options.Create(new AnthropicGatewayOptions { BaseUrl = "http://fake-anthropic:9000" }),
            compatibility);
        return new ClaudeCodeCliCompatibilityProbe(http, _cli, compatibility);
    }

    private static GatewayConfiguration Subscription(string? token = Token) =>
        GatewayConfiguration.Create(
            "antropic subscription",
            AnthropicProviderTypes.Subscription,
            Priority.From(4),
            "claude-opus-5-5",
            EffortLevel.Medium,
            ultraMode: false,
            token is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["oauthAccessToken"] = token });

    private static GatewayConfiguration ApiKeyGateway() =>
        GatewayConfiguration.Create(
            "ghost-cli",
            "api-key",
            Priority.From(1),
            "claude-fable-5.2",
            EffortLevel.Medium,
            ultraMode: false,
            new Dictionary<string, string> { ["baseUrl"] = "https://ghostcli.example", ["apiKey"] = "sk-third-party-0123456789" });

    private static string Result(bool isError, string text) =>
        $$"""{"type":"result","subtype":"success","is_error":{{(isError ? "true" : "false")}},"result":{{System.Text.Json.JsonSerializer.Serialize(text)}},"session_id":"s1"}""";

    [Fact]
    public async Task Subscription_stream_check_runs_the_cli_with_the_token_in_the_environment_only()
    {
        _cli.Next = new ClaudeCodeCliRun(0, Result(false, "ok"), "", TimedOut: false);

        var result = await CreateSut().RunAsync(Subscription(), CompatibilityCheck.AnthropicStream);

        Assert.Equal(CompatibilityOutcome.Passed, result.Outcome);
        Assert.Equal(200, result.HttpStatus);
        Assert.Equal("Claude Code CLI replied: ok", result.Detail);
        Assert.Equal(Token, _cli.Environment!["CLAUDE_CODE_OAUTH_TOKEN"]);
        Assert.DoesNotContain(_cli.Arguments!, argument => argument.Contains(Token, StringComparison.Ordinal));
        Assert.Equal(["-p", ClaudeCodeCliCompatibilityProbe.Prompt, "--output-format", "json", "--max-turns", "1", "--model", "claude-opus-5-5"], _cli.Arguments);
        Assert.Equal(TimeSpan.FromSeconds(42), _cli.Timeout);
        Assert.Equal(0, _handler.Calls);
    }

    [Fact]
    public async Task Subscription_messages_check_is_skipped_because_the_cli_covers_it()
    {
        var result = await CreateSut().RunAsync(Subscription(), CompatibilityCheck.AnthropicMessages);

        Assert.Equal(CompatibilityOutcome.Skipped, result.Outcome);
        Assert.Equal(ClaudeCodeCliCompatibilityProbe.CoveredByCli, result.Detail);
        Assert.Equal(0, _cli.Runs);
        Assert.Equal(0, _handler.Calls);
    }

    [Fact]
    public async Task Cli_api_error_reports_its_status_and_masks_the_token()
    {
        _cli.Next = new ClaudeCodeCliRun(1, Result(true, $"API Error: 401 {{\"type\":\"error\",\"error\":{{\"type\":\"authentication_error\",\"message\":\"bad {Token}\"}}}}"), "", TimedOut: false);

        var result = await CreateSut().RunAsync(Subscription(), CompatibilityCheck.AnthropicStream);

        Assert.Equal(CompatibilityOutcome.Failed, result.Outcome);
        Assert.Equal(401, result.HttpStatus);
        Assert.StartsWith("Claude Code CLI: API Error: 401", result.Detail);
        Assert.DoesNotContain(Token, result.Detail);
    }

    [Theory]
    [InlineData("Invalid API key · Please run /login", 401)]
    [InlineData("OAuth token has expired. Please obtain a new token.", 401)]
    [InlineData("API Error: 429 {\"type\":\"error\",\"error\":{\"type\":\"rate_limit_error\"}}", 429)]
    [InlineData("Something else went wrong", null)]
    public void Status_is_read_from_the_cli_error_text(string text, int? expected) =>
        Assert.Equal(expected, ClaudeCodeCliCompatibilityProbe.StatusOf(text));

    [Fact]
    public void A_timed_out_run_fails_without_status()
    {
        var result = ClaudeCodeCliCompatibilityProbe.Interpret(new ClaudeCodeCliRun(null, "", "", TimedOut: true), TimeSpan.FromSeconds(90));

        Assert.Equal(CompatibilityOutcome.Failed, result.Outcome);
        Assert.Null(result.HttpStatus);
        Assert.Equal("Claude Code CLI did not finish within 90 s", result.Detail);
    }

    [Fact]
    public void A_run_without_json_result_reports_stderr()
    {
        var result = ClaudeCodeCliCompatibilityProbe.Interpret(new ClaudeCodeCliRun(127, "", "  Error: something\n broke  ", TimedOut: false), TimeSpan.FromSeconds(90));

        Assert.Equal(CompatibilityOutcome.Failed, result.Outcome);
        Assert.Equal("Claude Code CLI exited with code 127 and no result: Error: something broke", result.Detail);
    }

    [Fact]
    public void A_success_flag_with_a_failing_exit_code_is_a_failure()
    {
        var result = ClaudeCodeCliCompatibilityProbe.Interpret(new ClaudeCodeCliRun(1, Result(false, "partial"), "", TimedOut: false), TimeSpan.FromSeconds(90));

        Assert.Equal(CompatibilityOutcome.Failed, result.Outcome);
    }

    [Fact]
    public void The_result_line_is_found_after_other_output()
    {
        var stdout = "warming up\n{\"type\":\"system\"}\n" + Result(false, "ok") + "\n";

        var result = ClaudeCodeCliCompatibilityProbe.Interpret(new ClaudeCodeCliRun(0, stdout, "", TimedOut: false), TimeSpan.FromSeconds(90));

        Assert.Equal(CompatibilityOutcome.Passed, result.Outcome);
    }

    [Fact]
    public async Task Missing_token_fails_without_running_the_cli()
    {
        var result = await CreateSut().RunAsync(Subscription(token: null), CompatibilityCheck.AnthropicStream);

        Assert.Equal(CompatibilityOutcome.Failed, result.Outcome);
        Assert.Contains("oauthAccessToken", result.Detail);
        Assert.Equal(0, _cli.Runs);
    }

    [Fact]
    public async Task Without_the_cli_installed_the_http_probe_runs()
    {
        _cli.Available = false;

        await CreateSut().RunAsync(Subscription(), CompatibilityCheck.AnthropicStream);

        Assert.Equal(0, _cli.Runs);
        Assert.Equal(1, _handler.Calls);
    }

    [Fact]
    public async Task With_the_cli_disabled_the_http_probe_runs()
    {
        await CreateSut(useCli: false).RunAsync(Subscription(), CompatibilityCheck.AnthropicMessages);

        Assert.Equal(0, _cli.Runs);
        Assert.Equal(1, _handler.Calls);
    }

    [Theory]
    [InlineData(CompatibilityCheck.AnthropicMessages)]
    [InlineData(CompatibilityCheck.AnthropicStream)]
    public async Task Other_provider_types_never_use_the_cli(CompatibilityCheck check)
    {
        await CreateSut().RunAsync(ApiKeyGateway(), check);

        Assert.Equal(0, _cli.Runs);
        Assert.Equal(1, _handler.Calls);
    }

    [Fact]
    public void Resolve_finds_nothing_for_a_missing_path() =>
        Assert.Null(ProcessClaudeCodeCliRunner.Resolve(Path.Combine(Path.GetTempPath(), "no-such-dir", "claude")));

    private sealed class FakeCliRunner : IClaudeCodeCliRunner
    {
        public bool Available { get; set; } = true;
        public ClaudeCodeCliRun Next { get; set; } = new(0, "", "", TimedOut: false);
        public int Runs { get; private set; }
        public IReadOnlyList<string>? Arguments { get; private set; }
        public IReadOnlyDictionary<string, string>? Environment { get; private set; }
        public TimeSpan Timeout { get; private set; }

        public bool IsAvailable => Available;

        public Task<ClaudeCodeCliRun> RunAsync(
            IReadOnlyList<string> arguments,
            IReadOnlyDictionary<string, string> environment,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            Runs++;
            Arguments = arguments;
            Environment = environment;
            Timeout = timeout;
            return Task.FromResult(Next);
        }
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("{}") });
        }
    }
}

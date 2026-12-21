using System.ComponentModel;
using System.Diagnostics;
using AiGatewayOrchestrator.Infrastructure.Configuration;
using Microsoft.Extensions.Options;

namespace AiGatewayOrchestrator.Infrastructure.Compatibility;

/// <summary>How one run of the official Claude Code CLI ended.</summary>
internal sealed record ClaudeCodeCliRun(int? ExitCode, string StandardOutput, string StandardError, bool TimedOut);

/// <summary>Runs the official Claude Code CLI (<c>claude</c>) headless; abstracted so the probe can be tested without it.</summary>
internal interface IClaudeCodeCliRunner
{
    /// <summary>True when the configured executable can be found (an absolute path that exists, or a name on PATH).</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Runs <c>claude</c> with <paramref name="arguments"/> and the extra <paramref name="environment"/>
    /// in an empty temporary home and working directory, deleted afterwards. Secrets travel only in
    /// <paramref name="environment"/>, never in the arguments (visible in the process list).
    /// </summary>
    Task<ClaudeCodeCliRun> RunAsync(
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string> environment,
        TimeSpan timeout,
        CancellationToken cancellationToken);
}

internal sealed class ProcessClaudeCodeCliRunner(IOptions<GatewayCompatibilityOptions> options) : IClaudeCodeCliRunner
{
    // Variables of the API's own environment that would change which credential or endpoint the CLI uses.
    private static readonly string[] InheritedVariablesToDrop =
    [
        "ANTHROPIC_API_KEY",
        "ANTHROPIC_AUTH_TOKEN",
        "ANTHROPIC_BASE_URL",
        "CLAUDE_CODE_OAUTH_TOKEN",
        "CLAUDE_CODE_USE_BEDROCK",
        "CLAUDE_CODE_USE_VERTEX",
        "CLAUDE_CONFIG_DIR",
    ];

    private string Executable => options.Value.ClaudeCodeCliPath;

    public bool IsAvailable => Resolve(Executable) is not null;

    public async Task<ClaudeCodeCliRun> RunAsync(
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string> environment,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var home = Directory.CreateTempSubdirectory("aigw-claude-");
        try
        {
            using var process = new Process { StartInfo = StartInfo(arguments, environment, home.FullName) };
            process.Start();
            return await WaitAsync(process, timeout, cancellationToken);
        }
        finally
        {
            TryDelete(home);
        }
    }

    private ProcessStartInfo StartInfo(IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, string home)
    {
        var info = new ProcessStartInfo(Resolve(Executable) ?? Executable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            WorkingDirectory = home,
        };
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);

        foreach (var name in InheritedVariablesToDrop)
            info.Environment.Remove(name);

        info.Environment["HOME"] = home;
        info.Environment["USERPROFILE"] = home;
        info.Environment["DISABLE_AUTOUPDATER"] = "1";
        info.Environment["CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"] = "1";
        foreach (var (name, value) in environment)
            info.Environment[name] = value;

        return info;
    }

    private static async Task<ClaudeCodeCliRun> WaitAsync(Process process, TimeSpan timeout, CancellationToken cancellationToken)
    {
        process.StandardInput.Close();
        var stdout = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderr = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            cancellationToken.ThrowIfCancellationRequested();
            return new ClaudeCodeCliRun(ExitCode: null, await stdout, await stderr, TimedOut: true);
        }

        return new ClaudeCodeCliRun(process.ExitCode, await stdout, await stderr, TimedOut: false);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            // Already exited.
        }
    }

    private static void TryDelete(DirectoryInfo directory)
    {
        try
        {
            directory.Delete(recursive: true);
        }
        catch (IOException)
        {
            // Best effort: the temp folder is cleaned by the OS eventually.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    // An absolute or relative path is used as is; a bare name is looked up on PATH (with the
    // Windows executable extensions when running there, for local development).
    internal static string? Resolve(string executable)
    {
        if (string.IsNullOrWhiteSpace(executable))
            return null;

        if (executable.Contains(Path.DirectorySeparatorChar) || executable.Contains(Path.AltDirectorySeparatorChar))
            return File.Exists(executable) ? executable : null;

        var extensions = OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd", ".bat", "" } : new[] { "" };
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(directory => extensions.Select(extension => Path.Combine(directory, executable + extension)))
            .FirstOrDefault(File.Exists);
    }
}

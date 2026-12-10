using System.Net;
using System.Text.Json;
using Xunit;

namespace AiGatewayOrchestrator.Api.Tests;

internal static class AuthTestHelpers
{
    public static async Task<string> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal((int)status, body.RootElement.GetProperty("status").GetInt32());
        return body.RootElement.GetProperty("detail").GetString() ?? "";
    }

    public static string SessionSetCookie(HttpResponseMessage response) =>
        Assert.Single(response.Headers.GetValues("Set-Cookie"), header => header.StartsWith("aigw_session=", StringComparison.Ordinal));
}

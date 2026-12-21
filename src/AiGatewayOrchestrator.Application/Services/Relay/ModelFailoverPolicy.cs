namespace AiGatewayOrchestrator.Application.Services.Relay;

/// <summary>What the router does after one (gateway, model) attempt failed.</summary>
internal enum FailoverStep
{
    /// <summary>The request itself is invalid (400/413 not about the model): every gateway would refuse it the same way.</summary>
    RejectRequest,

    /// <summary>The failure is about the model: try the same gateway's next model, if it has one.</summary>
    NextModel,

    /// <summary>The failure is about the gateway: skip its remaining models and try the next gateway.</summary>
    NextGateway,
}

/// <summary>
/// Classifies a failed attempt for per-gateway model fallbacks (the relay and the routing engine).
/// <list type="bullet">
/// <item>Model-level, the gateway's next model is tried: HTTP 403, 404, 429, 529, and a 400 whose
/// body (or, when the body is not available, the error message) mentions "model".</item>
/// <item>Request-level: any other 400, and 413 (<see cref="UpstreamFailoverPolicy.RejectsRequest"/>).</item>
/// <item>Gateway-level, the remaining models of that gateway are skipped: 401, no HTTP answer
/// (network error, timeout, broken stream), other 5xx and anything else.</item>
/// </list>
/// A model-level failure counts against the gateway's health only on its last model.
/// </summary>
internal static class ModelFailoverPolicy
{
    private const string ModelWord = "model";

    public static FailoverStep Classify(int? statusCode, string? detail) => statusCode switch
    {
        403 or 404 or 429 or 529 => FailoverStep.NextModel,
        400 when MentionsModel(detail) => FailoverStep.NextModel,
        { } status when UpstreamFailoverPolicy.RejectsRequest(status) => FailoverStep.RejectRequest,
        _ => FailoverStep.NextGateway,
    };

    /// <summary>
    /// <see cref="Classify"/> for a failure that can no longer be answered as a rejected request
    /// (the relay already decided to fail over, or a reply is already under way): a request-level
    /// status is then treated as the gateway's failure.
    /// </summary>
    public static FailoverStep ClassifyFailover(int? statusCode, string? detail) =>
        Classify(statusCode, detail) is FailoverStep.NextModel ? FailoverStep.NextModel : FailoverStep.NextGateway;

    /// <summary>
    /// True when the failure is reported to the gateway health tracker: a model-level failure only
    /// on the gateway's last model, a gateway-level failure always, a rejected request never.
    /// </summary>
    public static bool CountsAgainstGateway(FailoverStep step, bool isLastModel) =>
        step is FailoverStep.NextGateway || (step is FailoverStep.NextModel && isLastModel);

    private static bool MentionsModel(string? detail) =>
        detail is not null && detail.Contains(ModelWord, StringComparison.OrdinalIgnoreCase);
}

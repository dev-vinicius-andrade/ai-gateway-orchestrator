namespace AiGatewayOrchestrator.Application.Exceptions;

/// <summary>
/// An upstream event stream broke before its <c>message_stop</c> (connection lost, unreadable
/// stream, upstream <c>error</c> event). Distinct from failures before the reply started so the
/// relay can take the reply over on the next gateway. The message is a short, credential-free
/// reason that ends up in routing history.
/// </summary>
public sealed class UpstreamStreamInterruptedException(string reason, Exception? innerException = null)
    : Exception(reason, innerException);

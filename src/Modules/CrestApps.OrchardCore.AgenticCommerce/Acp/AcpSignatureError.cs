namespace CrestApps.OrchardCore.AgenticCommerce.Acp;

/// <summary>
/// Why an ACP request's signature isn't accepted: the HTTP status, ACP's error code and the message.
/// </summary>
/// <param name="StatusCode">The HTTP status.</param>
/// <param name="Code">ACP's error code.</param>
/// <param name="Message">The message.</param>
public sealed record AcpSignatureError(int StatusCode, string Code, string Message);

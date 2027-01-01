namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// An HTTP request a test site would have sent to another server, such as a webhook.
/// </summary>
/// <param name="ClientName">The name of the HTTP client that sent it.</param>
/// <param name="Method">The HTTP method.</param>
/// <param name="Url">The address.</param>
/// <param name="Body">The body, or <see langword="null"/> when it had none.</param>
public sealed record RecordedRequest(string ClientName, string Method, Uri Url, string Body);

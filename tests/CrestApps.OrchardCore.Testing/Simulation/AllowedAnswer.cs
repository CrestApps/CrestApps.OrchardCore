namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// How a server that a test lets its site reach answered a request.
/// </summary>
/// <param name="ClientName">The name of the HTTP client that sent the request.</param>
/// <param name="Url">The address.</param>
/// <param name="RequestKey">The same for a request and for every time it is sent again.</param>
/// <param name="StatusCode">The status, or <see langword="null"/> when no answer came.</param>
/// <param name="Error">Why no answer came, or <see langword="null"/>.</param>
public sealed record AllowedAnswer(string ClientName, Uri Url, string RequestKey, int? StatusCode, string Error)
{
    /// <summary>
    /// Gets when the request was sent, as a <see cref="System.Diagnostics.Stopwatch"/> timestamp.
    /// </summary>
    public long StartedAt { get; init; }

    /// <summary>
    /// Gets when the answer came or failed, as a <see cref="System.Diagnostics.Stopwatch"/> timestamp.
    /// </summary>
    public long EndedAt { get; init; }

    /// <summary>
    /// Gets the model that the answer names, or <see langword="null"/> when it names none. It is known once the answer was read.
    /// </summary>
    public string Model { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the server did what it was asked.
    /// </summary>
    public bool Succeeded => StatusCode is >= 200 and < 300;
}

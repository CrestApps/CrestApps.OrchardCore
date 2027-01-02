using System.Net;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.AccountingSync.Core.Providers;

/// <summary>
/// The answer of an accounting package's API: the parsed body when it succeeded, else why it failed and whether trying
/// again later may work.
/// </summary>
public sealed class AccountingApiResponse
{
    /// <summary>
    /// Gets whether the call succeeded.
    /// </summary>
    public bool Succeeded { get; init; }

    /// <summary>
    /// Gets the HTTP status code, or 0 when the package was not reached.
    /// </summary>
    public HttpStatusCode StatusCode { get; init; }

    /// <summary>
    /// Gets the parsed body, when there is one.
    /// </summary>
    public JsonNode Body { get; init; }

    /// <summary>
    /// Gets why the call failed.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets whether trying again later may work: the package was down, slow or busy.
    /// </summary>
    public bool CanRetry { get; init; }
}

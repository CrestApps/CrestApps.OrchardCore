using System.Text.Json;

namespace CrestApps.OrchardCore.DataConnectors.Http;

/// <summary>
/// Calls the API behind an HTTP-based data connection, for modules that integrate with a remote service and keep its
/// address and credentials as a data connection.
/// </summary>
/// <remarks>
/// A request carries the connection's credentials and headers. An OAuth token is cached until shortly before it expires
/// and asked for again once when the service answers 401. Throttled calls (429, honoring <c>Retry-After</c>), server
/// errors and lost connections are tried again a few times. Calls to the site's own network are refused unless the
/// configuration allows them, and an answer is read only up to the configured size.
/// </remarks>
public interface IDataConnectionHttpSender
{
    /// <summary>
    /// Sends a request and reads its answer as JSON.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">The token that cancels the call.</param>
    /// <returns>The answer, which the caller disposes.</returns>
    /// <exception cref="DataConnectorException">
    /// The service refused the credentials, still failed after the retries, or didn't answer with JSON. The message never
    /// holds a secret or a query string.
    /// </exception>
    Task<JsonDocument> SendForJsonAsync(DataConnectionHttpRequest request, CancellationToken cancellationToken = default);
}

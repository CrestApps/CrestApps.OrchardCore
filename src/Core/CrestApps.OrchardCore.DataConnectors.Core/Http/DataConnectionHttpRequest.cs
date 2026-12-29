using System.Net.Http;

namespace CrestApps.OrchardCore.DataConnectors.Http;

/// <summary>
/// A call to the API behind an HTTP-based data connection.
/// </summary>
public sealed class DataConnectionHttpRequest
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DataConnectionHttpRequest"/> class.
    /// </summary>
    /// <param name="connection">The connection, with the reader of its secrets.</param>
    /// <param name="path">
    /// The path and query string, relative to the connection's base URL, or an absolute URL on the same server.
    /// </param>
    public DataConnectionHttpRequest(DataConnectorContext connection, string path)
    {
        ArgumentNullException.ThrowIfNull(connection);

        Connection = connection;
        Path = path;
    }

    /// <summary>
    /// Gets the connection, with the reader of its secrets.
    /// </summary>
    public DataConnectorContext Connection { get; }

    /// <summary>
    /// Gets the path and query string, relative to the connection's base URL.
    /// </summary>
    public string Path { get; }

    /// <summary>
    /// Gets the method. A request can be sent more than once, so use one the service can safely repeat.
    /// </summary>
    public HttpMethod Method { get; init; } = HttpMethod.Get;

    /// <summary>
    /// Gets what creates the body, called for each attempt, or <see langword="null"/> for none.
    /// </summary>
    public Func<HttpContent> CreateContent { get; init; }

    /// <summary>
    /// Gets the settings to call the service with instead of the connection's saved ones, for a service that always
    /// signs in the same way, or <see langword="null"/>. Their tokens are kept apart from those of the saved settings.
    /// </summary>
    public HttpConnectionSettings Settings { get; init; }
}

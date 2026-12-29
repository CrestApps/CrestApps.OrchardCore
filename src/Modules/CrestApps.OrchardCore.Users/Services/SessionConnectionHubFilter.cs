using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Closes a hub connection when the session it was opened with ends, on every hub. A connection opened without a session
/// of the sign-in cookie, such as one with an access token or a visitor's, is left alone.
/// </summary>
internal sealed class SessionConnectionHubFilter : IHubFilter
{
    private static readonly object _sessionKey = new();

    private readonly SessionConnections _connections;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionConnectionHubFilter"/> class.
    /// </summary>
    /// <param name="connections">The live connections of the sessions.</param>
    /// <param name="logger">The logger.</param>
    public SessionConnectionHubFilter(
        SessionConnections connections,
        ILogger<SessionConnectionHubFilter> logger)
    {
        _connections = connections;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        await next(context);

        // Added once the hub accepted it: the end of a connection the hub refused is never reported here.
        if (context.Context.GetHttpContext() is { } httpContext &&
            httpContext.Items.TryGetValue(typeof(SignedInSession), out var value) &&
            value is SignedInSession session)
        {
            context.Context.Items[_sessionKey] = session;
            _connections.Add(session, context.Context.ConnectionId, () => Close(context.Context));
        }
    }

    /// <inheritdoc/>
    public async Task OnDisconnectedAsync(HubLifetimeContext context, Exception exception, Func<HubLifetimeContext, Exception, Task> next)
    {
        try
        {
            await next(context, exception);
        }
        finally
        {
            if (context.Context.Items.Remove(_sessionKey, out var session))
            {
                _connections.Remove((SignedInSession)session, context.Context.ConnectionId);
            }
        }
    }

    // A client told to stop with Abort doesn't connect again on its own. This one may: when the session ended it is
    // refused, and when the session was active on another server it goes on.
    private void Close(HubCallerContext connection)
    {
        try
        {
            if (connection.Features.Get<IConnectionLifetimeNotificationFeature>() is { } lifetime)
            {
                lifetime.RequestClose();
            }
            else
            {
                connection.Abort();
            }

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Closed the live connection '{ConnectionId}' because its session ended.", connection.ConnectionId);
            }
        }
        catch (Exception exception)
        {
            // It runs on a timer, where an exception would end the process, and the session's other connections must
            // still close.
            _logger.LogWarning(exception, "Could not close the live connection '{ConnectionId}' of a session that ended.", connection.ConnectionId);
        }
    }
}

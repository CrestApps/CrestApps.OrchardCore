using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Asks the tenant's <see cref="ISessionActivitySource"/>s whether a person was active since their session was last used.
/// </summary>
internal static class SessionActivity
{
    /// <summary>
    /// Gets when the person was last active.
    /// </summary>
    /// <param name="services">The services of the tenant.</param>
    /// <param name="session">The session.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The time, or <see langword="null"/> when they weren't active since the session was last used.</returns>
    public static async Task<DateTimeOffset?> FindLastAsync(IServiceProvider services, SignedInSession session, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(session.UserId))
        {
            return null;
        }

        var now = services.GetRequiredService<IClock>().UtcNow;
        var last = session.LastSeen.UtcDateTime;

        foreach (var source in services.GetServices<ISessionActivitySource>())
        {
            try
            {
                if (await source.GetLastActiveUtcAsync(session.UserId, session.LastSeen.UtcDateTime, cancellationToken) is { } active && active > last)
                {
                    last = active < now ? active : now;
                }
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Asked on each request of an idle session, the ones that lead to the sign-in page included.
                services.GetRequiredService<ILoggerFactory>()
                    .CreateLogger(typeof(SessionActivity))
                    .LogError(exception, "'{Source}' could not say whether a person is still active. Their session goes on only if they were active otherwise.", source.GetType().Name);
            }
        }

        return last > session.LastSeen.UtcDateTime ? new DateTimeOffset(DateTime.SpecifyKind(last, DateTimeKind.Utc)) : null;
    }

    /// <summary>
    /// Creates the same question for a caller outside a request, such as a timer. It has no answer when it fails.
    /// </summary>
    /// <param name="shellHost">The shell host.</param>
    /// <param name="shellSettings">The tenant.</param>
    /// <param name="logger">The logger.</param>
    public static Func<SignedInSession, Task<DateTimeOffset?>> InScopeOf(IShellHost shellHost, ShellSettings shellSettings, ILogger logger)
        => async session =>
        {
            DateTimeOffset? last = null;

            try
            {
                var scope = await shellHost.GetScopeAsync(shellSettings);

                await scope.UsingAsync(async inner => last = await FindLastAsync(inner.ServiceProvider, session));
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Could not find out whether the person is still active, such as on a call. The live connections of their session are closed; the page connects again if the session goes on.");
            }

            return last;
        };
}

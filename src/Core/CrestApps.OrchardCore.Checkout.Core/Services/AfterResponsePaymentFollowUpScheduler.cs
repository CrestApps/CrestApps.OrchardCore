using CrestApps.OrchardCore.Core.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The default <see cref="IPaymentFollowUpScheduler"/>: in a request whose response hasn't started, each piece of work
/// runs after the response was sent (<see cref="AfterResponseWork"/>), so a provider's webhook is answered at once.
/// Otherwise, such as inside another after-response callback (a Stripe webhook's inbox runs its events there, and a
/// callback added that late may never run), it runs as a deferred task of the current scope. Either way it runs in a fresh
/// scope of its own, after the current scope committed.
/// </summary>
public sealed class AfterResponsePaymentFollowUpScheduler : IPaymentFollowUpScheduler
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IShellHost _shellHost;
    private readonly ShellSettings _shellSettings;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AfterResponsePaymentFollowUpScheduler"/> class.
    /// </summary>
    public AfterResponsePaymentFollowUpScheduler(
        IHttpContextAccessor httpContextAccessor,
        IShellHost shellHost,
        ShellSettings shellSettings,
        ILogger<AfterResponsePaymentFollowUpScheduler> logger)
    {
        _httpContextAccessor = httpContextAccessor;
        _shellHost = shellHost;
        _shellSettings = shellSettings;
        _logger = logger;
    }

    /// <inheritdoc/>
    public Task ScheduleAsync(IReadOnlyList<Func<IServiceProvider, Task>> work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        foreach (var item in work)
        {
            if (_httpContextAccessor.HttpContext is { Response.HasStarted: false } httpContext)
            {
                AfterResponseWork.Schedule(httpContext, _shellHost, _shellSettings, scope => item(scope.ServiceProvider), _logger);
            }
            else
            {
                ShellScope.AddDeferredTask(scope => item(scope.ServiceProvider));
            }
        }

        return Task.CompletedTask;
    }
}

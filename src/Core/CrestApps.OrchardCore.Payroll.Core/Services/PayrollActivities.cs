using System.Security.Claims;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Tells the observers what a person did to one of payroll's tax records.
/// </summary>
public sealed class PayrollActivities
{
    private readonly IEnumerable<IPayrollActivityObserver> _observers;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollActivities"/> class.
    /// </summary>
    /// <param name="observers">Who is told.</param>
    /// <param name="httpContextAccessor">The request, for who did it.</param>
    public PayrollActivities(IEnumerable<IPayrollActivityObserver> observers, IHttpContextAccessor httpContextAccessor)
    {
        _observers = observers;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// Tells the observers.
    /// </summary>
    /// <param name="activity">What was done; who did it is the request's user unless it says.</param>
    /// <param name="user">Who did it, or <see langword="null"/> for the request's user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task TellAsync(PayrollActivity activity, ClaimsPrincipal user = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(activity);

        user ??= _httpContextAccessor.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated == true)
        {
            activity.Actor ??= user.Identity.Name;
            activity.ActorId ??= user.FindFirstValue(ClaimTypes.NameIdentifier);
        }

        foreach (var observer in _observers)
        {
            await observer.DoneAsync(activity, cancellationToken);
        }
    }
}

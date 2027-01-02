using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Names the people who may still approve a pay run, so that somebody who can't process it yet knows whom to ask.
/// </summary>
internal static class PayRunApprovers
{
    // One more than a sentence shows, so that it can say that there are others.
    private const int MaxNames = AIToolCallText.MaxNames;

    /// <summary>
    /// Lists who may decide the approval a pay run waits for.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="run">The pay run.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The first names, or none when the run waits for nobody or the names can't be told.</returns>
    public static async Task<IReadOnlyList<string>> ListAsync(IServiceProvider services, PayRun run, CancellationToken cancellationToken)
    {
        if (run.Status != PayRunStatus.PendingApproval || string.IsNullOrEmpty(run.ApprovalRequestId)
            || services.GetService<IApprovalRequestManager>() is not { } requests
            || services.GetService<IApprovalService>() is not { } approvals
            || services.GetService<UserManager<IUser>>() is not { } users
            || await requests.FindByIdAsync(run.ApprovalRequestId, cancellationToken) is not { } request)
        {
            return [];
        }

        var displayNames = services.GetService<IDisplayNameProvider>();
        var names = new List<string>();

        foreach (var userId in (await approvals.GetApproverUserIdsAsync(request, cancellationToken)).Take(MaxNames + 1))
        {
            if (await users.FindByIdAsync(userId) is { } user)
            {
                var name = displayNames is null ? null : await displayNames.GetAsync(user, cancellationToken);

                names.Add(string.IsNullOrWhiteSpace(name) ? user.UserName : name);
            }
        }

        return names;
    }
}

using System.Security.Claims;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Who may type an amount on a filing, and the record of who did.
/// </summary>
internal static class PayrollFilingCorrections
{
    /// <summary>The longest reason a filing keeps.</summary>
    public const int LongestReason = 500;

    /// <summary>
    /// Says why an amount can't be typed or taken back by a user. An amount on a person's statement is their pay, so the
    /// person changes it only when the site lets people change their own pay.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="filing">The filing.</param>
    /// <param name="correction">The amount.</param>
    /// <param name="user">The user, or <see langword="null"/> for the system.</param>
    /// <param name="S">The localizer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The reason, or <see langword="null"/> when they may.</returns>
    public static async Task<string> RefusalAsync(IServiceProvider services, PayrollFiling filing, PayrollFilingCorrection correction, ClaimsPrincipal user, IStringLocalizer S, CancellationToken cancellationToken)
    {
        if (correction.Reason?.Length > LongestReason)
        {
            return S["Keep the reason to {0} characters.", LongestReason];
        }

        if (user is null || string.IsNullOrEmpty(correction.ProfileId))
        {
            return null;
        }

        var staffMemberId = await StaffMemberAsync(services, filing, correction, cancellationToken);

        return string.IsNullOrEmpty(staffMemberId) || await services.GetRequiredService<IPayProfileService>().MayChangePayOfAsync(user, staffMemberId, cancellationToken)
            ? null
            : S["You can't type or remove amounts on your own statement: ask someone else to."];
    }

    /// <summary>
    /// Tells the observers that an amount was typed, replaced or taken back.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="filing">The filing.</param>
    /// <param name="correction">The amount.</param>
    /// <param name="kind">What was done.</param>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public static async Task TellAsync(IServiceProvider services, PayrollFiling filing, PayrollFilingCorrection correction, PayrollActivityKind kind, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (services.GetService<PayrollActivities>() is not { } activities)
        {
            return;
        }

        await activities.TellAsync(
            new PayrollActivity
            {
                Kind = kind,
                RecordId = filing.ItemId,
                EmployerId = filing.EmployerId,
                StaffMemberId = await StaffMemberAsync(services, filing, correction, cancellationToken),
                Detail = $"{filing.Form} {filing.Period}, box {correction.Box}{(string.IsNullOrEmpty(correction.Jurisdiction) ? string.Empty : ", " + correction.Jurisdiction)}",
                Reason = correction.Reason,
            },
            user,
            cancellationToken);
    }

    // A person who has no statement in the filing any more is still found by their pay profile.
    private static async Task<string> StaffMemberAsync(IServiceProvider services, PayrollFiling filing, PayrollFilingCorrection correction, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(correction.ProfileId)
            ? null
            : filing.People.FirstOrDefault(person => person.ProfileId == correction.ProfileId)?.StaffMemberId
                ?? (await services.GetRequiredService<IPayProfileManager>().FindByIdAsync(correction.ProfileId, cancellationToken))?.StaffMemberId;
}

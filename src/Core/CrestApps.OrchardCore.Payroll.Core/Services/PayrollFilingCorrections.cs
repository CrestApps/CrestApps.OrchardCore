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

        return await MayChangeAsync(services, filing, correction, user, cancellationToken)
            ? null
            : S["You can't type or remove amounts on your own statement: ask someone else to."];
    }

    /// <summary>
    /// Removes a draft with the amounts typed on it, which preparing it again doesn't bring back: each is recorded as taken
    /// back, and a user who may not take one back can't remove the draft.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="filings">The filings.</param>
    /// <param name="filing">The draft.</param>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when an amount is on the user's own statement, and nothing was removed.</returns>
    public static async Task<bool> RemoveDraftAsync(IServiceProvider services, IPayrollFilingManager filings, PayrollFiling filing, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        foreach (var correction in filing.Corrections)
        {
            if (!await MayChangeAsync(services, filing, correction, user, cancellationToken))
            {
                return false;
            }
        }

        await filings.DeleteAsync(filing, cancellationToken);

        foreach (var correction in filing.Corrections)
        {
            await TellAsync(services, filing, correction, PayrollActivityKind.FilingAmountRemoved, user, cancellationToken);
        }

        return true;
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

    private static async Task<bool> MayChangeAsync(IServiceProvider services, PayrollFiling filing, PayrollFilingCorrection correction, ClaimsPrincipal user, CancellationToken cancellationToken)
        => user is null
            || await StaffMemberAsync(services, filing, correction, cancellationToken) is not { Length: > 0 } staffMemberId
            || await services.GetRequiredService<IPayProfileService>().MayChangePayOfAsync(user, staffMemberId, cancellationToken);

    // A person who has no statement in the filing any more is still found by their pay profile.
    private static async Task<string> StaffMemberAsync(IServiceProvider services, PayrollFiling filing, PayrollFilingCorrection correction, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(correction.ProfileId)
            ? null
            : filing.People.FirstOrDefault(person => person.ProfileId == correction.ProfileId)?.StaffMemberId
                ?? (await services.GetRequiredService<IPayProfileManager>().FindByIdAsync(correction.ProfileId, cancellationToken))?.StaffMemberId;
}

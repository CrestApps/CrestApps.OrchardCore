using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Approvals.Core.Services;

/// <summary>
/// The default <see cref="IApprovalDelegationService"/>: today is the site's (or the signed-in user's) day, through
/// <see cref="ILocalClock"/>.
/// </summary>
public sealed class ApprovalDelegationService : IApprovalDelegationService
{
    /// <summary>
    /// The longest a delegation may last, in days.
    /// </summary>
    public const int MaxDays = 366;

    private readonly IApprovalDelegationStore _store;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationService"/> class.
    /// </summary>
    /// <param name="store">The delegations.</param>
    /// <param name="localClock">The clock of the site's time zone.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ApprovalDelegationService(IApprovalDelegationStore store, ILocalClock localClock, IStringLocalizer<ApprovalDelegationService> stringLocalizer)
    {
        _store = store;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ApprovalDelegation>> ListForDelegateAsync(string delegateUserId, string type, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(delegateUserId))
        {
            return [];
        }

        var today = await TodayAsync();

        return [.. (await _store.ListAsync(null, delegateUserId, today, cancellationToken)).Where(delegation => delegation.Covers(today, type))];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ApprovalDelegation>> ListForDelegatorAsync(string delegatorUserId, string type, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(delegatorUserId))
        {
            return [];
        }

        var today = await TodayAsync();

        return [.. (await _store.ListAsync(delegatorUserId, null, today, cancellationToken)).Where(delegation => delegation.Covers(today, type))];
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Validate(ApprovalDelegation delegation)
    {
        ArgumentNullException.ThrowIfNull(delegation);

        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(delegation.DelegatorUserId))
        {
            errors.Add(S["Choose whose approvals are handed over."]);
        }

        if (string.IsNullOrWhiteSpace(delegation.DelegateUserId))
        {
            errors.Add(S["Choose who decides in their place."]);
        }
        else if (string.Equals(delegation.DelegatorUserId, delegation.DelegateUserId, StringComparison.Ordinal))
        {
            errors.Add(S["A person can't hand their approvals to themselves."]);
        }

        if (delegation.StartsOn == default || delegation.EndsOn == default)
        {
            errors.Add(S["Choose the first and the last day."]);
        }
        else if (delegation.EndsOn < delegation.StartsOn)
        {
            errors.Add(S["The last day is before the first."]);
        }
        else if (delegation.EndsOn.DayNumber - delegation.StartsOn.DayNumber >= MaxDays)
        {
            errors.Add(S["A delegation lasts a year at most."]);
        }

        return errors;
    }

    private async Task<DateOnly> TodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
}

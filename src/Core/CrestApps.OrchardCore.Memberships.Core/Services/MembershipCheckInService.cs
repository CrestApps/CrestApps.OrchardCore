using CrestApps.OrchardCore.Memberships.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Memberships.Services;

/// <summary>
/// Front-desk check-in: finds the membership a card belongs to, refuses one that ended or has no visits left, and
/// records the visit, using one of its visits when they are counted. A card checked in again the same day (in the site's
/// time zone) is let in without using another visit or recording another one, so a member who steps out and back in,
/// or is scanned twice, pays once.
/// </summary>
public sealed class MembershipCheckInService
{
    private readonly IMembershipStore _memberships;
    private readonly IMembershipVisitStore _visits;
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;
    private readonly IEnumerable<IMembershipObserver> _observers;

    public MembershipCheckInService(
        IMembershipStore memberships,
        IMembershipVisitStore visits,
        IClock clock,
        ILocalClock localClock,
        IEnumerable<IMembershipObserver> observers)
    {
        _memberships = memberships;
        _visits = visits;
        _clock = clock;
        _localClock = localClock;
        _observers = observers;
    }

    /// <summary>
    /// Checks in the person whose card was scanned or typed.
    /// </summary>
    /// <param name="card">The card number as scanned or typed: case, spaces and dashes don't matter.</param>
    /// <param name="checkedInBy">The user name of whoever checks them in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What the check-in found.</returns>
    public async Task<MembershipCheckInResult> CheckInAsync(string card, string checkedInBy, CancellationToken cancellationToken = default)
    {
        var cardNumber = MembershipCards.Normalize(card);

        if (cardNumber is null || await _memberships.FindByCardAsync(cardNumber, cancellationToken) is not { } membership)
        {
            return new MembershipCheckInResult { Status = MembershipCheckInStatus.UnknownCard };
        }

        var member = membership.CardNumber == cardNumber ? null : membership.Members?.FirstOrDefault(entry => entry.CardNumber == cardNumber);
        var name = member?.Name ?? membership.UserName;
        var now = _clock.UtcNow;

        // An end date that passed ends it now, even before the hourly task does.
        if (membership.Status != MembershipStatus.Active || membership.EndsUtc is { } ends && ends <= now)
        {
            return new MembershipCheckInResult { Status = MembershipCheckInStatus.Ended, Membership = membership, Name = name };
        }

        if (await _visits.FindLatestByCardAsync(cardNumber, await GetStartOfTodayUtcAsync(), cancellationToken) is { } earlier)
        {
            return new MembershipCheckInResult { Status = MembershipCheckInStatus.AlreadyCheckedIn, Membership = membership, Name = name, Visit = earlier };
        }

        if (membership.VisitsLeft is <= 0)
        {
            return new MembershipCheckInResult { Status = MembershipCheckInStatus.NoVisitsLeft, Membership = membership, Name = name };
        }

        if (membership.VisitsLeft is { } left)
        {
            membership.VisitsLeft = left - 1;
        }

        membership.LastVisitUtc = now;
        membership.ModifiedUtc = now;

        var visit = new MembershipVisit
        {
            ItemId = global::OrchardCore.IdGenerator.GenerateId(),
            MembershipId = membership.ItemId,
            CardNumber = cardNumber,
            MemberId = member?.MemberId,
            Name = name,
            Title = membership.Title,
            CheckedInUtc = now,
            CheckedInBy = checkedInBy,
            VisitsLeft = membership.VisitsLeft,
        };

        await _memberships.UpdateAsync(membership, cancellationToken);
        await _visits.CreateAsync(visit, cancellationToken);

        foreach (var observer in _observers)
        {
            await observer.CheckedInAsync(membership, visit, cancellationToken);
        }

        return new MembershipCheckInResult { Status = MembershipCheckInStatus.CheckedIn, Membership = membership, Name = name, Visit = visit };
    }

    private async Task<DateTime> GetStartOfTodayUtcAsync()
    {
        var localNow = await _localClock.GetLocalNowAsync();

        // Midnight's own offset, not now's: they differ on a daylight-saving day.
        return await _localClock.ConvertToUtcAsync(DateTime.SpecifyKind(localNow.Date, DateTimeKind.Unspecified));
    }
}

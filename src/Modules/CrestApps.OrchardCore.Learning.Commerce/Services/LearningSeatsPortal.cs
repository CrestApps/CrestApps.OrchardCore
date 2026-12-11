using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Learning.Commerce.Models;
using CrestApps.OrchardCore.Learning.Commerce.ViewModels;
using CrestApps.OrchardCore.Learning.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Commerce.Services;

/// <summary>
/// What the Learning seats page of the customer portal does, for that page and the seat AI tools alike: find the
/// signed-in person's account when they are its admin, list its seat pools with who holds each seat and their
/// progress, and check that a pool or a seat belongs to that account. Nobody acts on another account.
/// </summary>
public sealed class LearningSeatsPortal
{
    private readonly ILicensePoolService _pools;
    private readonly IAccountMemberService _members;
    private readonly IEnrollmentStore _enrollments;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearningSeatsPortal"/> class.
    /// </summary>
    public LearningSeatsPortal(ILicensePoolService pools, IAccountMemberService members, IEnrollmentStore enrollments)
    {
        _pools = pools;
        _members = members;
        _enrollments = enrollments;
    }

    /// <summary>
    /// Finds the account the person is an admin of.
    /// </summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The account, or <see langword="null"/> when the person is no account's admin.</returns>
    public async Task<ContentItem> FindAdminAccountAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var membership = await _members.FindMembershipAsync(user, cancellationToken);

        return membership?.IsAdmin == true ? membership.Account : null;
    }

    /// <summary>
    /// Lists an account's seat pools: the seats left, who holds or was invited to each seat with their enrollment, and
    /// the members without a seat.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The page's model.</returns>
    public async Task<LearningSeatsViewModel> BuildAsync(ContentItem account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        var members = Members(account);
        var pools = new List<LearningSeatsPool>();

        foreach (var pool in await _pools.ListForAccountAsync(account.ContentItemId, cancellationToken))
        {
            var seats = (await _pools.ListSeatsAsync(pool.ItemId, cancellationToken)).Where(seat => seat.State != LicenseSeatState.Removed).ToArray();
            var rows = new List<LearningSeatsRow>();

            foreach (var seat in seats)
            {
                var held = seat.State == LicenseSeatState.Assigned
                    ? await _enrollments.ListByGrantAsync(LearningCommerceConstants.SeatSource, seat.ItemId, cancellationToken)
                    : [];

                rows.Add(new LearningSeatsRow
                {
                    Seat = seat,
                    Name = members.FirstOrDefault(member => member.UserId == seat.UserId)?.UserName ?? seat.Email,
                    Enrollment = held.Count > 0 ? held[0] : null,
                });
            }

            pools.Add(new LearningSeatsPool
            {
                Pool = pool,
                Remaining = await _pools.GetRemainingAsync(pool, cancellationToken),
                Seats = rows,
                MembersWithoutSeat = members.Where(member => seats.All(seat => seat.UserId != member.UserId)).ToArray(),
            });
        }

        return new LearningSeatsViewModel { AccountName = account.DisplayText, Pools = pools };
    }

    /// <summary>
    /// Finds a pool of the person's account.
    /// </summary>
    /// <param name="user">The signed-in person, an admin of the account.</param>
    /// <param name="poolId">The pool.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The pool, or <see langword="null"/> when it is not one of the account the person administers.</returns>
    public async Task<LicensePool> FindOwnPoolAsync(ClaimsPrincipal user, string poolId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(poolId))
        {
            return null;
        }

        var account = await FindAdminAccountAsync(user, cancellationToken);
        var pool = await _pools.FindAsync(poolId, cancellationToken);

        return account is not null && pool?.AccountId == account.ContentItemId ? pool : null;
    }

    /// <summary>
    /// Finds a seat of a pool of the person's account.
    /// </summary>
    /// <param name="user">The signed-in person, an admin of the account.</param>
    /// <param name="poolId">The pool, or <see langword="null"/> to look in every pool of the account.</param>
    /// <param name="seatId">The seat.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The seat, or <see langword="null"/> when it is not a seat of the account the person administers.</returns>
    public async Task<LicenseSeat> FindOwnSeatAsync(ClaimsPrincipal user, string poolId, string seatId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(seatId))
        {
            return null;
        }

        IEnumerable<LicensePool> pools;

        if (!string.IsNullOrEmpty(poolId))
        {
            pools = await FindOwnPoolAsync(user, poolId, cancellationToken) is { } pool ? [pool] : [];
        }
        else
        {
            var account = await FindAdminAccountAsync(user, cancellationToken);

            pools = account is null ? [] : await _pools.ListForAccountAsync(account.ContentItemId, cancellationToken);
        }

        foreach (var pool in pools)
        {
            if ((await _pools.ListSeatsAsync(pool.ItemId, cancellationToken)).FirstOrDefault(seat => seat.ItemId == seatId) is { } seat)
            {
                return seat;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the members of an account.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <returns>The members.</returns>
    public static IReadOnlyList<AccountMember> Members(ContentItem account)
        => account is not null && account.TryGet<AccountMembersPart>(out var part) ? [.. part.Members ?? []] : [];
}

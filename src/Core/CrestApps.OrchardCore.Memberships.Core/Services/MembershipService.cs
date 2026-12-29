using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Memberships.Services;

/// <summary>
/// Memberships bought with orders: a paid order makes or extends one and puts the buyer in its roles; a refunded or
/// canceled order, the end date, or the store ends it and takes them out of the roles nothing else, such as another
/// membership or a subscription, still gives them. Roles go through <see cref="IRoleGrantService"/>, keyed by the
/// membership, for its buyer and for each of its people who is a user, and only the roles a purchase may grant
/// (<see cref="GetGrantableRolesAsync"/>) are given. It also keeps the people a membership covers,
/// their cards, and the renewal reminders.
/// </summary>
public sealed class MembershipService
{
    private readonly IMembershipStore _memberships;
    private readonly IUserService _userService;
    private readonly IRoleGrantService _roleGrantService;
    private readonly IRoleGrantPolicy _roleGrantPolicy;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly IEnumerable<IMembershipObserver> _observers;
    private readonly ILogger _logger;

    public MembershipService(
        IMembershipStore memberships,
        IUserService userService,
        IRoleGrantService roleGrantService,
        IRoleGrantPolicy roleGrantPolicy,
        ISiteService siteService,
        IClock clock,
        IEnumerable<IMembershipObserver> observers = null,
        ILogger<MembershipService> logger = null)
    {
        _memberships = memberships;
        _userService = userService;
        _roleGrantService = roleGrantService;
        _roleGrantPolicy = roleGrantPolicy;
        _siteService = siteService;
        _clock = clock;
        _observers = observers ?? [];
        _logger = (ILogger)logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// Returns the IDs of the order's lines that already made or extended a membership.
    /// </summary>
    /// <param name="order">The paid order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<ISet<string>> GetGrantedLineIdsAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (string.IsNullOrEmpty(order.UserId))
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var granted = (await _memberships.ListByUserAsync(order.UserId, cancellationToken))
            .Where(membership => membership.OrderIds.Contains(order.ItemId))
            .Select(membership => membership.ContentItemId)
            .ToHashSet(StringComparer.Ordinal);

        return (order.Lines ?? [])
            .Where(line => line.LineId is not null && line.ContentItemId is not null && granted.Contains(line.ContentItemId))
            .Select(line => line.LineId)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Makes or extends a membership for one line of a paid order, from <paramref name="part"/> of the product version
    /// it bought. A guest's order makes none, since there's no account to put in a role.
    /// </summary>
    /// <param name="order">The paid order.</param>
    /// <param name="line">The membership line.</param>
    /// <param name="part">The membership part of the purchased version of the line's product.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when a membership was made or extended.</returns>
    public async Task<bool> GrantLineAsync(Order order, OrderLine line, MembershipPart part, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(line);

        // Every path that grants a membership ends here, so the roles a purchase may give are checked here too: a
        // product saved by a recipe or an API write, not through the editor, still never grants an excluded role or
        // one outside the store's allowlist. One that names roles of which none may be granted, and counts no visits,
        // would give its buyer nothing.
        var roleNames = await GetGrantableRolesAsync(part?.RoleNames);

        if (part is null)
        {
            return false;
        }

        var namedCount = (part.RoleNames ?? []).Where(role => !string.IsNullOrWhiteSpace(role)).Select(role => role.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count();

        if (roleNames.Length < namedCount)
        {
            _logger.LogWarning(
                "Order '{OrderId}' bought the membership '{ContentItemId}', which names roles a purchase may not grant, so its buyer gets only {GrantedCount} of {NamedCount}. Choose other roles on the product, or allow them in the membership settings.",
                order.ItemId, line.ContentItemId, roleNames.Length, namedCount);
        }

        if (GivesNothing(part, roleNames) ||
            string.IsNullOrEmpty(order.UserId) ||
            await _userService.GetUserByUniqueIdAsync(order.UserId) is not { } user)
        {
            return false;
        }

        var now = _clock.UtcNow;
        var memberships = await _memberships.ListByUserAsync(order.UserId, cancellationToken);

        // The same order twice, such as a payment confirmed again, extends nothing.
        if (memberships.Any(membership => membership.OrderIds.Contains(order.ItemId) && membership.ContentItemId == line.ContentItemId))
        {
            return false;
        }

        var current = memberships.FirstOrDefault(membership => membership.ContentItemId == line.ContentItemId && membership.Status == MembershipStatus.Active);
        var units = Math.Max(1, line.Quantity);

        if (current is null)
        {
            current = new Membership
            {
                ItemId = global::OrchardCore.IdGenerator.GenerateId(),
                UserId = order.UserId,
                UserName = user.UserName,
                ContentItemId = line.ContentItemId,
                Title = line.Title,
                StartsUtc = now,
                EndsUtc = MembershipPeriods.Extend(now, null, part.DurationDays, line.Quantity),
                Status = MembershipStatus.Active,
                CreatedUtc = now,
            };

            current.OrderIds.Add(order.ItemId);
            current.RoleNames = roleNames;
            current.MaxPeople = Math.Max(1, part.MaxPeople);
            current.VisitsLeft = part.Visits > 0 ? part.Visits * units : null;
            current.ReminderDays = Math.Max(0, part.ReminderDays);
            current.CardNumber = await NewCardNumberAsync(cancellationToken);
            current.ModifiedUtc = now;

            await _memberships.CreateAsync(current, cancellationToken);
        }
        else
        {
            // One that doesn't end stays so.
            current.EndsUtc = current.EndsUtc is null ? null : MembershipPeriods.Extend(now, current.EndsUtc, part.DurationDays, line.Quantity);
            current.RoleNames = [.. current.RoleNames.Union(roleNames, StringComparer.OrdinalIgnoreCase)];
            current.MaxPeople = Math.Max(current.MaxPeople, Math.Max(1, part.MaxPeople));

            // Visits add up; one whose visits weren't counted stays so.
            if (current.VisitsLeft is { } left && part.Visits > 0)
            {
                current.VisitsLeft = left + (part.Visits * units);
            }

            current.ReminderDays = Math.Max(0, part.ReminderDays);

            // A new end date is a new reminder.
            current.ReminderSentUtc = null;
            current.OrderIds.Add(order.ItemId);
            current.ModifiedUtc = now;

            await EnsureCardsCoreAsync(current, cancellationToken);
            await _memberships.UpdateAsync(current, cancellationToken);
        }

        await GrantRolesAsync(current);

        return true;
    }

    /// <summary>
    /// Whether a membership would give its buyer nothing: it names roles, a purchase may grant none of them
    /// (<see cref="GetGrantableRolesAsync"/>), and it counts no visits. Such a product must not be sold.
    /// </summary>
    /// <param name="part">The membership part of the product.</param>
    public async Task<bool> GivesNothingAsync(MembershipPart part)
        => part?.RoleNames is { Length: > 0 } && GivesNothing(part, await GetGrantableRolesAsync(part.RoleNames));

    /// <summary>
    /// Returns the roles of <paramref name="roleNames"/> a membership purchase may grant: never a system role or the
    /// administrator role, whatever the tenant named it (<see cref="IRoleGrantPolicy.IsGrantableAsync"/>); only the
    /// store's <see cref="MembershipSettings.GrantableRoles"/> when it names any; and, when it names none, no role that
    /// holds a security-critical permission, such as managing users or assigning roles
    /// (<see cref="IRoleGrantPolicy.IsSecurityCriticalAsync"/>).
    /// </summary>
    /// <param name="roleNames">The roles a product names.</param>
    public async Task<string[]> GetGrantableRolesAsync(IEnumerable<string> roleNames)
    {
        var candidates = new List<string>();

        foreach (var role in (roleNames ?? []).Where(role => !string.IsNullOrWhiteSpace(role)).Select(role => role.Trim()).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (await _roleGrantPolicy.IsGrantableAsync(role))
            {
                candidates.Add(role);
            }
        }

        if (candidates.Count == 0)
        {
            return [];
        }

        var allowed = (await _siteService.GetSettingsAsync<MembershipSettings>()).GrantableRoles;

        if (allowed is { Length: > 0 })
        {
            return [.. candidates.Where(role => allowed.Contains(role, StringComparer.OrdinalIgnoreCase))];
        }

        var grantable = new List<string>();

        foreach (var role in candidates)
        {
            if (!await _roleGrantPolicy.IsSecurityCriticalAsync(role))
            {
                grantable.Add(role);
            }
        }

        return [.. grantable];
    }

    /// <summary>
    /// Gives a membership, and each of its people, a card number they don't have yet, such as a membership made before
    /// cards, and saves it when one was given.
    /// </summary>
    /// <param name="membership">The membership.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when a card number was given.</returns>
    public async Task<bool> EnsureCardsAsync(Membership membership, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(membership);

        if (!await EnsureCardsCoreAsync(membership, cancellationToken))
        {
            return false;
        }

        membership.ModifiedUtc = _clock.UtcNow;
        await _memberships.UpdateAsync(membership, cancellationToken);

        return true;
    }

    /// <summary>
    /// Adds a person to a membership, with their own card, while it covers fewer people than it may. A person who is a
    /// user is put in the membership's roles too.
    /// </summary>
    /// <param name="membership">The membership.</param>
    /// <param name="name">The person's name, shown at check-in.</param>
    /// <param name="party">The record the person is, or an empty reference.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The member added, or <see langword="null"/> when the membership has no room or has ended.</returns>
    public async Task<MembershipMember> AddMemberAsync(Membership membership, string name, PartyRef party, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(membership);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        membership.Members ??= [];

        // The buyer is one of the people it covers. A record already covered takes no second place.
        if (membership.Status != MembershipStatus.Active
            || membership.Members.Count + 1 >= Math.Max(1, membership.MaxPeople)
            || Covers(membership, party))
        {
            return null;
        }

        var now = _clock.UtcNow;
        var member = new MembershipMember
        {
            MemberId = global::OrchardCore.IdGenerator.GenerateId(),
            Name = name.Trim().Length > 255 ? name.Trim()[..255] : name.Trim(),
            Party = party.IsEmpty ? default : party,
            CardNumber = await NewCardNumberAsync(cancellationToken),
            AddedUtc = now,
        };

        membership.Members.Add(member);
        await EnsureCardsCoreAsync(membership, cancellationToken);
        membership.ModifiedUtc = now;

        await _memberships.UpdateAsync(membership, cancellationToken);

        if (GetUserId(member) is { } userId)
        {
            foreach (var role in await GetGrantableRolesAsync(membership.RoleNames))
            {
                await _roleGrantService.GrantAsync(userId, role, MembershipsConstants.RoleGrantSourceName, membership.ItemId);
            }
        }

        return member;
    }

    /// <summary>
    /// Takes a person off a membership. Their card stops working, and a person who is a user is taken out of the
    /// membership's roles unless they are still its buyer or another of its people.
    /// </summary>
    /// <param name="membership">The membership.</param>
    /// <param name="memberId">The member's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the member was found and taken off.</returns>
    public async Task<bool> RemoveMemberAsync(Membership membership, string memberId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(membership);

        var member = membership.Members?.FirstOrDefault(entry => entry.MemberId == memberId);

        if (member is null)
        {
            return false;
        }

        membership.Members.Remove(member);
        membership.ModifiedUtc = _clock.UtcNow;

        await _memberships.UpdateAsync(membership, cancellationToken);

        if (membership.Status == MembershipStatus.Active &&
            GetUserId(member) is { } userId &&
            userId != membership.UserId &&
            !membership.Members.Any(entry => GetUserId(entry) == userId))
        {
            foreach (var role in membership.RoleNames ?? [])
            {
                await _roleGrantService.RevokeAsync(userId, role, MembershipsConstants.RoleGrantSourceName, membership.ItemId);
            }
        }

        return true;
    }

    /// <summary>
    /// Ends the membership one line of an order bought or extended, when the order is refunded in full or canceled.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="line">The line.</param>
    /// <param name="reason">Why it ends.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task RevokeLineAsync(Order order, OrderLine line, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(line);

        foreach (var membership in await _memberships.ListByOrderAsync(order.UserId, order.ItemId, cancellationToken))
        {
            if (membership.Status == MembershipStatus.Active && membership.ContentItemId == line.ContentItemId)
            {
                await EndAsync(membership, MembershipStatus.Revoked, reason, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Ends a membership, and takes its member out of the roles it put them in that nothing else still gives them.
    /// </summary>
    public async Task EndAsync(Membership membership, MembershipStatus status, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(membership);

        // Revoked while it's still active, so a membership from before grants were recorded is reported with the roles
        // it put its member in, and only those are taken away.
        foreach (var userId in GetUserIds(membership))
        {
            foreach (var role in membership.RoleNames ?? [])
            {
                await _roleGrantService.RevokeAsync(userId, role, MembershipsConstants.RoleGrantSourceName, membership.ItemId);
            }
        }

        var now = _clock.UtcNow;

        membership.Status = status;
        membership.EndedReason = reason;
        membership.ModifiedUtc = now;

        if (status == MembershipStatus.Revoked && (membership.EndsUtc is null || membership.EndsUtc > now))
        {
            membership.EndsUtc = now;
        }

        await _memberships.UpdateAsync(membership, cancellationToken);
    }

    /// <summary>
    /// Ends the memberships whose end date passed.
    /// </summary>
    public async Task<int> ExpireAsync(int take, CancellationToken cancellationToken = default)
    {
        var ended = await _memberships.ListEndedAsync(_clock.UtcNow, take, cancellationToken);

        foreach (var membership in ended)
        {
            await EndAsync(membership, MembershipStatus.Expired, reason: null, cancellationToken);
        }

        return ended.Count;
    }

    /// <summary>
    /// Tells the observers about the memberships whose buyers are due a renewal reminder, and records that they were
    /// reminded, so each end date is reminded once.
    /// </summary>
    /// <param name="take">The most memberships to remind.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of memberships reminded.</returns>
    public async Task<int> RemindAsync(int take, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var due = await _memberships.ListRenewalDueAsync(now, take, cancellationToken);

        foreach (var membership in due)
        {
            // Recorded first, so a reminder that fails isn't sent again every hour.
            membership.ReminderSentUtc = now;
            membership.ModifiedUtc = now;

            await _memberships.UpdateAsync(membership, cancellationToken);

            foreach (var observer in _observers)
            {
                try
                {
                    await observer.RenewalDueAsync(membership, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // One failing reminder doesn't hold up the others.
                    _logger.LogError(ex, "Reminding the buyer of membership '{MembershipId}' to renew it failed in '{Observer}'.", membership.ItemId, observer.GetType().Name);
                }
            }
        }

        return due.Count;
    }

    /// <summary>
    /// Returns the users a membership puts in its roles: its buyer, and each of its people who is a user.
    /// </summary>
    public static IReadOnlyList<string> GetUserIds(Membership membership)
    {
        ArgumentNullException.ThrowIfNull(membership);

        var userIds = new List<string>();

        if (!string.IsNullOrEmpty(membership.UserId))
        {
            userIds.Add(membership.UserId);
        }

        foreach (var member in membership.Members ?? [])
        {
            if (GetUserId(member) is { } userId && !userIds.Contains(userId, StringComparer.Ordinal))
            {
                userIds.Add(userId);
            }
        }

        return userIds;
    }

    /// <summary>
    /// Whether the membership covers this record already: the buyer, when it is their user, or a person on it.
    /// </summary>
    public static bool Covers(Membership membership, PartyRef party)
    {
        ArgumentNullException.ThrowIfNull(membership);

        if (party.IsEmpty)
        {
            return false;
        }

        if (party.Kind == PartyKinds.User && string.Equals(party.Id, membership.UserId, StringComparison.Ordinal))
        {
            return true;
        }

        return membership.Members?.Any(member => member.Party == party) == true;
    }

    private static bool GivesNothing(MembershipPart part, string[] grantableRoles)
        => part.RoleNames is { Length: > 0 } && grantableRoles.Length == 0 && part.Visits <= 0;

    private static string GetUserId(MembershipMember member)
        => member.Party.Kind == PartyKinds.User && !string.IsNullOrEmpty(member.Party.Id) ? member.Party.Id : null;

    private async Task GrantRolesAsync(Membership membership)
    {
        var roleNames = await GetGrantableRolesAsync(membership.RoleNames);

        foreach (var userId in GetUserIds(membership))
        {
            foreach (var role in roleNames)
            {
                await _roleGrantService.GrantAsync(userId, role, MembershipsConstants.RoleGrantSourceName, membership.ItemId);
            }
        }
    }

    private async Task<bool> EnsureCardsCoreAsync(Membership membership, CancellationToken cancellationToken)
    {
        var given = false;

        if (string.IsNullOrEmpty(membership.CardNumber))
        {
            membership.CardNumber = await NewCardNumberAsync(cancellationToken);
            given = true;
        }

        foreach (var member in membership.Members ?? [])
        {
            if (string.IsNullOrEmpty(member.CardNumber))
            {
                member.CardNumber = await NewCardNumberAsync(cancellationToken);
                given = true;
            }
        }

        return given;
    }

    private async Task<string> NewCardNumberAsync(CancellationToken cancellationToken)
    {
        // Ten characters of 32 make a repeat all but impossible; a card number already taken is drawn again anyway.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var cardNumber = MembershipCards.Generate();

            if (await _memberships.FindByCardAsync(cardNumber, cancellationToken) is null)
            {
                return cardNumber;
            }
        }

        return MembershipCards.Generate();
    }
}

/// <summary>
/// How long a membership lasts.
/// </summary>
public static class MembershipPeriods
{
    /// <summary>
    /// Returns when a membership ends once <paramref name="units"/> more of <paramref name="days"/> are added: from its
    /// current end when it hasn't passed, else from now. Zero days never ends.
    /// </summary>
    public static DateTime? Extend(DateTime utcNow, DateTime? currentEndUtc, int days, int units)
    {
        if (days <= 0)
        {
            return null;
        }

        var from = currentEndUtc is { } end && end > utcNow ? end : utcNow;

        return from.AddDays((double)days * Math.Max(1, units));
    }
}

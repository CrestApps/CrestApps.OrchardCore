using System.Security.Claims;
using CrestApps.OrchardCore.Checkout.Core;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// Decides whose saved payment methods a signed-in person manages from their storefront account: the parties they have
/// <see cref="PartyAccess.Billing"/> for (an account they are a billing admin of), with the
/// <see cref="CheckoutPermissions.ManageOwnPaymentMethods"/> permission. A party that pays with another party's payment
/// methods (<see cref="PartyBillingProfile.PaymentMethodOwner"/>), such as a customer record paying with its user's
/// cards, keeps none of its own, so it has no page.
/// </summary>
public sealed class PartyPaymentMethodsAccess
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IPartyMembershipService _membership;
    private readonly IPartyBillingProfileService _billingProfiles;
    private readonly IPartyDirectory _directory;

    /// <summary>
    /// Initializes a new instance of the <see cref="PartyPaymentMethodsAccess"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="membership">The party membership service; <see langword="null"/> when no module keeps party members.</param>
    /// <param name="billingProfiles">The billing profile service; <see langword="null"/> when no module keeps billing profiles.</param>
    /// <param name="directory">The party directory; <see langword="null"/> when no module keeps parties.</param>
    public PartyPaymentMethodsAccess(
        IAuthorizationService authorizationService,
        IPartyMembershipService membership = null,
        IPartyBillingProfileService billingProfiles = null,
        IPartyDirectory directory = null)
    {
        _authorizationService = authorizationService;
        _membership = membership;
        _billingProfiles = billingProfiles;
        _directory = directory;
    }

    /// <summary>
    /// Finds the party an address names among those whose saved payment methods the person manages: themselves, or one of
    /// the parties <see cref="ListAsync"/> lists. The kind in the address compares without case, as party kinds do, so
    /// the reference returned, not the one in the address, is the one payment methods are kept under.
    /// </summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="kind">The kind of party in the address.</param>
    /// <param name="id">The party's id in the address.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The party, or an empty reference when the person does not manage its payment methods.</returns>
    public async Task<PartyRef> FindAsync(ClaimsPrincipal user, string kind, string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(kind) || string.IsNullOrEmpty(id) || GetUserId(user) is not { } userId ||
            !await _authorizationService.AuthorizeAsync(user, CheckoutPermissions.ManageOwnPaymentMethods))
        {
            return default;
        }

        if (string.Equals(kind, PartyKinds.User, StringComparison.OrdinalIgnoreCase))
        {
            return string.Equals(id, userId, StringComparison.Ordinal) ? new PartyRef(PartyKinds.User, userId) : default;
        }

        return (await GetPartiesAsync(userId, cancellationToken))
            .FirstOrDefault(party => string.Equals(party.Kind, kind, StringComparison.OrdinalIgnoreCase) && string.Equals(party.Id, id, StringComparison.Ordinal));
    }

    /// <summary>
    /// Lists the parties other than the person themselves whose saved payment methods they manage, with their names.
    /// </summary>
    /// <param name="user">The signed-in person.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<IReadOnlyList<(PartyRef Party, string Name)>> ListAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (GetUserId(user) is not { } userId ||
            !await _authorizationService.AuthorizeAsync(user, CheckoutPermissions.ManageOwnPaymentMethods))
        {
            return [];
        }

        var parties = new List<(PartyRef Party, string Name)>();

        foreach (var party in await GetPartiesAsync(userId, cancellationToken))
        {
            parties.Add((party, await GetNameAsync(party, cancellationToken)));
        }

        return parties;
    }

    /// <summary>
    /// Gets the party's name, or its identifier when no source names it.
    /// </summary>
    /// <param name="party">The party.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<string> GetNameAsync(PartyRef party, CancellationToken cancellationToken = default)
    {
        var name = _directory is null ? null : await _directory.GetNameAsync(party, cancellationToken);

        return string.IsNullOrWhiteSpace(name) ? party.Id : name;
    }

    /// <summary>
    /// Gets the names of the users who added payment methods, by user id. A user no source names, such as one deleted since,
    /// is left out.
    /// </summary>
    /// <param name="userIds">The user ids; empty ones and repeats are ignored.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<IReadOnlyDictionary<string, string>> GetUserNamesAsync(IEnumerable<string> userIds, CancellationToken cancellationToken = default)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);

        if (_directory is null)
        {
            return names;
        }

        foreach (var id in (userIds ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            // The contact's name alone: the name in a list of users to pick from also shows their e-mail address.
            if (await _directory.GetContactInfoAsync(new PartyRef(PartyKinds.User, id), cancellationToken) is { Name: { Length: > 0 } name })
            {
                names[id] = name;
            }
        }

        return names;
    }

    /// <summary>
    /// Gets the name and billing e-mail address to give a payment provider for the party.
    /// </summary>
    /// <param name="party">The party.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task<(string Name, string Email)> GetBillingContactAsync(PartyRef party, CancellationToken cancellationToken = default)
    {
        var profile = _billingProfiles is null ? null : await _billingProfiles.GetAsync(party, cancellationToken);
        var name = profile?.Contact?.Name;

        return (string.IsNullOrWhiteSpace(name) ? await GetNameAsync(party, cancellationToken) : name, profile?.Contact?.Email);
    }

    // The parties other than the user themselves that they pay for and that keep payment methods of their own.
    private async Task<IReadOnlyList<PartyRef>> GetPartiesAsync(string userId, CancellationToken cancellationToken)
    {
        if (_membership is null)
        {
            return [];
        }

        var parties = new List<PartyRef>();

        foreach (var party in await _membership.GetPartiesAsync(userId, PartyAccess.Billing, cancellationToken))
        {
            if (party.IsEmpty || string.Equals(party.Kind, PartyKinds.User, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (_billingProfiles is not null &&
                await _billingProfiles.GetAsync(party, cancellationToken) is { PaymentMethodOwner.IsEmpty: false })
            {
                continue;
            }

            parties.Add(party);
        }

        return parties;
    }

    private static string GetUserId(ClaimsPrincipal user)
        => user?.Identity?.IsAuthenticated == true && user.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            ? userId
            : null;
}

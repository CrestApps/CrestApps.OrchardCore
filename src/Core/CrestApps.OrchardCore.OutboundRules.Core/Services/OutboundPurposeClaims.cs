using System.Security.Claims;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Lets an editor ask what its calls and texts are for. Anything else than marketing has looser rules, so saying so is a
/// claim: it needs a permission, and the record keeps who made it.
/// </summary>
public sealed class OutboundPurposeClaims
{
    private readonly IAuthorizationService _authorizationService;
    private readonly ConsentPurposeNames _names;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundPurposeClaims"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="names">The names of the purposes.</param>
    /// <param name="clock">The clock.</param>
    public OutboundPurposeClaims(
        IAuthorizationService authorizationService,
        ConsentPurposeNames names,
        IClock clock)
    {
        _authorizationService = authorizationService;
        _names = names;
        _clock = clock;
    }

    /// <summary>
    /// Returns a purpose as a record keeps it: nothing for marketing, which is what no claim means.
    /// </summary>
    /// <param name="purpose">The purpose a person chose.</param>
    public static string ToStored(string purpose)
    {
        var known = OutboundPurposes.Choosable.FirstOrDefault(candidate => string.Equals(candidate, purpose?.Trim(), StringComparison.OrdinalIgnoreCase));

        return known is null or ConsentPurposes.Marketing ? null : known;
    }

    /// <summary>
    /// Returns whether a purpose is one a person can choose, or none.
    /// </summary>
    /// <param name="purpose">The purpose.</param>
    public static bool IsChoosable(string purpose)
        => string.IsNullOrWhiteSpace(purpose) || OutboundPurposes.Choosable.Contains(purpose.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Makes the claim of a person who chose a purpose.
    /// </summary>
    /// <param name="user">The person, or <see langword="null"/> when nobody is signed in, such as during a setup.</param>
    /// <param name="purpose">The purpose they chose.</param>
    /// <param name="current">The claim the record has.</param>
    /// <returns>The claim to store, or <see langword="null"/> when the person may not make it.</returns>
    public async Task<OutboundPurposeClaim> ClaimAsync(ClaimsPrincipal user, string purpose, OutboundPurposeClaim current)
    {
        ArgumentNullException.ThrowIfNull(current);

        if (!IsChoosable(purpose))
        {
            return null;
        }

        var wanted = ToStored(purpose);

        // Going back to marketing only makes the rules stricter.
        if (wanted is null)
        {
            return new OutboundPurposeClaim(null, null, null);
        }

        if (string.Equals(wanted, ToStored(current.Purpose), StringComparison.Ordinal))
        {
            return current;
        }

        return await MayClaimAsync(user) ? Stamp(user, wanted) : null;
    }

    /// <summary>
    /// Completes a claim that a recipe brought without saying who made it and when.
    /// </summary>
    /// <param name="user">The person who runs the recipe, if any.</param>
    /// <param name="claim">The claim the recipe brought.</param>
    public OutboundPurposeClaim Complete(ClaimsPrincipal user, OutboundPurposeClaim claim)
    {
        ArgumentNullException.ThrowIfNull(claim);

        var stored = ToStored(claim.Purpose);

        return stored is null
            ? new OutboundPurposeClaim(null, null, null)
            : claim.SetUtc is null ? Stamp(user, stored) : claim with { Purpose = stored };
    }

    /// <summary>
    /// Fills the field that asks for a purpose.
    /// </summary>
    /// <param name="model">The field.</param>
    /// <param name="user">The person who edits.</param>
    /// <param name="current">The purpose the record has.</param>
    /// <param name="emptyText">What leaving the choice open means, or <see langword="null"/> when it means marketing.</param>
    public async Task PopulateAsync(OutboundPurposeViewModel model, ClaimsPrincipal user, string current, string emptyText = null)
    {
        ArgumentNullException.ThrowIfNull(model);

        var stored = ToStored(current);
        var mayClaim = await MayClaimAsync(user);

        model.ContactPurpose = emptyText is null ? stored ?? ConsentPurposes.Marketing : current;
        model.CanClaim = mayClaim;
        model.Purposes =
        [
            .. emptyText is null ? Array.Empty<SelectListItem>() : [new SelectListItem(emptyText, string.Empty)],
            .. OutboundPurposes.Choosable
                .Where(purpose => mayClaim || purpose == ConsentPurposes.Marketing || purpose == stored)
                .Select(purpose => new SelectListItem(_names.Describe(purpose), purpose)),
        ];
    }

    private async Task<bool> MayClaimAsync(ClaimsPrincipal user)
        => user is not null && await _authorizationService.AuthorizeAsync(user, OutboundRulesPermissions.ManageOutboundRules);

    private OutboundPurposeClaim Stamp(ClaimsPrincipal user, string purpose)
        => new(purpose, user?.FindFirstValue(ClaimTypes.NameIdentifier), _clock.UtcNow);
}

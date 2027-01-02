using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Entities;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Subscriptions.Core.Handlers;

/// <summary>
/// Records the terms a buyer accepted once their purchase is complete, which is when a new customer has an account.
/// </summary>
public sealed class SiteTermsCheckoutHandler : CheckoutHandlerBase
{
    private readonly SoldSiteTerms _terms;
    private readonly UserManager<IUser> _userManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteTermsCheckoutHandler"/> class.
    /// </summary>
    /// <param name="terms">The terms.</param>
    /// <param name="userManager">The users, for the name of a buyer who gave none.</param>
    public SiteTermsCheckoutHandler(
        SoldSiteTerms terms,
        UserManager<IUser> userManager)
    {
        _terms = terms;
        _userManager = userManager;
    }

    /// <inheritdoc/>
    public override async Task CompletedAsync(CheckoutFlowCompletedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var session = context.Flow.Session;

        // A guest has no account to record it for. The evidence stays on their checkout.
        if (string.IsNullOrEmpty(session.OwnerId) || _terms.Find(session) is not { } acceptance)
        {
            return;
        }

        var contact = session.TryGet<CheckoutContactInfo>(out var info) ? info : null;
        var name = contact?.DisplayName ?? contact?.Email ?? (await _userManager.FindByIdAsync(session.OwnerId))?.UserName;

        await _terms.RecordAsync(acceptance, session.OwnerId, name);
    }
}

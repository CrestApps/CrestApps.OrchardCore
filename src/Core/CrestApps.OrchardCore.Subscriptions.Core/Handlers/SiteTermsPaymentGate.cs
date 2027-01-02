using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Subscriptions.Core.Handlers;

/// <summary>
/// Refuses the payment of a site whose buyer didn't accept the terms as they are now, and a live payment while the terms
/// are not approved.
/// </summary>
public sealed class SiteTermsPaymentGate : ICheckoutPaymentGate
{
    private readonly SoldSiteTerms _terms;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteTermsPaymentGate"/> class.
    /// </summary>
    /// <param name="terms">The terms.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteTermsPaymentGate(
        SoldSiteTerms terms,
        IStringLocalizer<SiteTermsPaymentGate> stringLocalizer)
    {
        _terms = terms;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task BeginningAsync(CheckoutPaymentBeginningContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var session = context.Flow.Session;

        if (!session.Steps.Any(step => step.Key == SubscriptionConstants.StepKey.TenantProvisioning))
        {
            return;
        }

        if (_terms.IsLivePayment(context.ProviderKey) && !await _terms.AreApprovedAsync(cancellationToken))
        {
            context.Refuse(S["This plan can't be bought yet: the store hasn't finished its terms. You weren't charged."]);

            return;
        }

        var acceptance = _terms.Find(session);

        if ((await _terms.GetStandingsAsync(session.OwnerId, cancellationToken))
            .Any(standing => !standing.IsSigned && acceptance?.Has(standing.Document.ItemId, standing.Document.GetCurrentVersion().Number) != true))
        {
            context.Refuse(S["Our terms changed since you started. Go back to 'Your new site', read them and accept them. You weren't charged."]);
        }
    }
}

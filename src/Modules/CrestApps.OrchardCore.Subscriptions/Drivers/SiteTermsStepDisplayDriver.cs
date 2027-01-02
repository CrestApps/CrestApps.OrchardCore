using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Subscriptions.Drivers;

/// <summary>
/// Asks the buyer of a site to accept the terms, under the details of the site. A buyer who accepted them as they are now
/// isn't asked.
/// </summary>
internal sealed class SiteTermsStepDisplayDriver : CheckoutFlowDisplayDriver
{
    private readonly SoldSiteTerms _terms;
    private readonly SiteTermsForm _form;

    public SiteTermsStepDisplayDriver(
        SoldSiteTerms terms,
        SiteTermsForm form)
    {
        _terms = terms;
        _form = form;
    }

    /// <inheritdoc/>
    protected override string StepKey
        => SubscriptionConstants.StepKey.TenantProvisioning;

    /// <inheritdoc/>
    protected override async Task<IDisplayResult> EditStepAsync(CheckoutFlow flow, BuildEditorContext context)
    {
        var outstanding = (await _terms.GetStandingsAsync(flow.Session.OwnerId)).Where(standing => !standing.IsSigned).ToArray();

        if (outstanding.Length == 0)
        {
            return null;
        }

        var acceptance = _terms.Find(flow.Session);

        return Initialize<SiteTermsViewModel>("SiteTermsStep", model =>
        {
            _form.Populate(model, outstanding);
            model.Accept = outstanding.All(standing => acceptance?.Has(standing.Document.ItemId, standing.Document.GetCurrentVersion().Number) == true);
        }).Location("Content:20");
    }

    /// <inheritdoc/>
    protected override async Task<IDisplayResult> UpdateStepAsync(CheckoutFlow flow, UpdateEditorContext context)
    {
        var outstanding = (await _terms.GetStandingsAsync(flow.Session.OwnerId)).Where(standing => !standing.IsSigned).ToArray();

        if (outstanding.Length == 0)
        {
            return null;
        }

        var model = new SiteTermsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (_form.FindError(model, outstanding) is { } error)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Accept), error);
            context.Updater.ModelState.Remove($"{Prefix}.{nameof(model.Shown)}");
        }
        else
        {
            flow.Session.TryGet<CheckoutContactInfo>(out var contact);

            _terms.Keep(flow.Session, await _terms.AcceptAsync(outstanding.Select(standing => standing.Document), contact?.DisplayName, contact?.Email, flow.Session.OwnerId));
        }

        return await EditStepAsync(flow, context);
    }
}

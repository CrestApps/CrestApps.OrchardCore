using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Keeps collecting automatically to the account it was chosen for, however the agreement is saved: the choice is written
/// down with its account, and an agreement that is saved with another account is collected by hand.
/// </summary>
internal sealed class AgreementCollectionHandler : CatalogEntryHandlerBase<Agreement>
{
    /// <inheritdoc/>
    public override Task CreatingAsync(CreatingContext<Agreement> context, CancellationToken cancellationToken = default)
        => KeepAsync(context.Model);

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<Agreement> context, CancellationToken cancellationToken = default)
    {
        // An import that says so itself chooses it for the account it brings.
        if (context.Data?[nameof(Agreement.Properties)]?[nameof(AgreementBillingTerms)] is JsonObject chosen
            && chosen[nameof(AgreementBillingTerms.CollectionMode)] is not null
            && chosen[nameof(AgreementBillingTerms.CollectionAccountId)] is null
            && context.Model.TryGet<AgreementBillingTerms>(out var terms))
        {
            terms.CollectionAccountId = null;
            context.Model.Put(terms);
        }

        return KeepAsync(context.Model);
    }

    private static Task KeepAsync(Agreement agreement)
    {
        if (!agreement.TryGet<AgreementBillingTerms>(out var terms) || terms.CollectionMode != AgreementCollectionMode.AutoPay)
        {
            return Task.CompletedTask;
        }

        switch (AgreementBillingReader.IsForItsAccount(agreement, terms))
        {
            case null when !string.IsNullOrEmpty(agreement.AccountId):
                terms.CollectionAccountId = agreement.AccountId;
                agreement.Put(terms);
                break;
            case false:
                // Which account it was chosen for stays, to say why the agreement is collected by hand.
                terms.CollectionMode = AgreementCollectionMode.Manual;
                agreement.Put(terms);
                break;
        }

        return Task.CompletedTask;
    }
}

using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Gives an account's billing profile the invoice grouping chosen on the account.
/// </summary>
public sealed class AccountInvoiceGroupingProfileSource : IPartyBillingProfileSource
{
    private readonly IContentManager _contentManager;

    public AccountInvoiceGroupingProfileSource(IContentManager contentManager)
    {
        _contentManager = contentManager;
    }

    /// <inheritdoc/>
    public string Kind => PartyKinds.Account;

    /// <inheritdoc/>
    public async Task ContributeAsync(PartyRef party, PartyBillingProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (party.IsEmpty)
        {
            return;
        }

        var account = await _contentManager.GetAsync(party.Id, VersionOptions.Published)
            ?? await _contentManager.GetAsync(party.Id, VersionOptions.Latest);

        if (account is not null && account.TryGet<AccountInvoicingPart>(out var part) && part.InvoiceGroupingPolicy is { Length: > 0 } policy)
        {
            profile.InvoiceGroupingPolicy = policy;
        }
    }
}

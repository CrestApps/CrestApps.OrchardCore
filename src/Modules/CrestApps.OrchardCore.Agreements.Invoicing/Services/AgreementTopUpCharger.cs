using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Charges the price of a top-up: it is written on the agreement's record in the transaction that adds the hours, and put
/// on an invoice once that is saved. The same purchase is charged once.
/// </summary>
internal sealed class AgreementTopUpCharger : IAgreementTopUpCharger
{
    private readonly AgreementBillingStore _records;
    private readonly AgreementPaymentSetup _setup;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly IStringLocalizer S;

    public AgreementTopUpCharger(
        AgreementBillingStore records,
        AgreementPaymentSetup setup,
        ISiteService siteService,
        IClock clock,
        IStringLocalizer<AgreementTopUpCharger> stringLocalizer)
    {
        _records = records;
        _setup = setup;
        _siteService = siteService;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<string> ChargeAsync(Agreement agreement, AgreementEntitlement entitlement, EntitlementPurchase purchase, decimal price, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(entitlement);
        ArgumentNullException.ThrowIfNull(purchase);

        if (price <= 0)
        {
            return null;
        }

        if (await _records.FindByIdAsync(agreement.ItemId, cancellationToken) is not { } record)
        {
            return S["The agreement isn't billed yet. Try again once its billing has started."];
        }

        if (string.IsNullOrEmpty(record.Currency) || !string.IsNullOrEmpty(agreement.Currency) && !string.Equals(record.Currency, agreement.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return S["The agreement's currency isn't the one it is billed in."];
        }

        var key = AgreementBillingReader.KeyOfTopUp(purchase.Id);

        var amount = CurrencyScale.Round(price, record.Currency);

        if (record.Charges.Find(charge => charge.Key == key) is { } written)
        {
            // Tried again for a purchase that wasn't saved, perhaps at another price since.
            if (written.InvoiceId is null && written.Amount != amount)
            {
                written.Amount = amount;
                await _records.UpdateAsync(record, cancellationToken);
            }

            return null;
        }

        if (AgreementBillingReader.CollectionModeOf(agreement, record) == AgreementCollectionMode.AutoPay && !await _setup.CanChargeAsync(agreement, cancellationToken))
        {
            return S["The account has no default payment method to charge."];
        }

        var today = await SiteDates.GetTodayAsync(_siteService, _clock);

        record.Charges.Add(new AgreementBillingCharge
        {
            Key = key,
            Kind = AgreementBillingChargeKind.TopUp,
            Description = S["Top-up: {0}", string.IsNullOrWhiteSpace(entitlement.Name) ? agreement.Name : entitlement.Name],
            Quantity = 1,
            Amount = amount,
            ServiceStart = purchase.From,
            ServiceEnd = purchase.To,
            DueDate = today,
            CreatedUtc = _clock.UtcNow,
        });
        record.IsSettled = false;
        await _records.UpdateAsync(record, cancellationToken);

        return null;
    }
}

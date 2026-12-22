using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Adds what was billed of an agreement, less what was credited, to its profitability.
/// </summary>
internal sealed class AgreementBillingProfitabilitySource : IAgreementProfitabilitySource
{
    private readonly AgreementBillingStore _records;

    public AgreementBillingProfitabilitySource(AgreementBillingStore records)
    {
        _records = records;
    }

    /// <inheritdoc/>
    public async Task ContributeAsync(Agreement agreement, AgreementProfitabilityInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);
        ArgumentNullException.ThrowIfNull(input);

        if (await _records.FindByIdAsync(agreement.ItemId, cancellationToken) is not { } record)
        {
            return;
        }

        input.Currency ??= record.Currency;

        foreach (var charge in record.Charges.Where(charge => charge.InvoiceId is not null))
        {
            input.Revenue.Add(new ProfitabilityRevenue(charge.Kind.ToString(), charge.ServiceStart ?? charge.DueDate, charge.Amount, record.Currency, Billed: true));
        }
    }
}

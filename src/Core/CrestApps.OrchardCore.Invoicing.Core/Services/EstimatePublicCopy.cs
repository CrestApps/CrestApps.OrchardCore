using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Makes the copy of an estimate its customer sees on the public page and in its PDF (plan M10): what the estimate offers,
/// and nothing staff keep for themselves: no cost, no rate card, no margin approval, no internal note, no history.
/// </summary>
public static class EstimatePublicCopy
{
    /// <summary>
    /// Copies what the customer may see of an estimate.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns>A new estimate that holds no cost.</returns>
    public static Estimate ForCustomer(Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        return new Estimate
        {
            ItemId = estimate.ItemId,
            Number = estimate.Number,
            BillTo = estimate.BillTo,
            Issuer = estimate.Issuer,
            Currency = estimate.Currency,
            ExchangeRate = estimate.ExchangeRate,
            BaseCurrency = estimate.BaseCurrency,
            PricesIncludeTax = estimate.PricesIncludeTax,
            Lines = [.. (estimate.Lines ?? []).Select(CopyLine)],
            Charges = estimate.Charges,
            Taxes = estimate.Taxes,
            Totals = estimate.Totals,
            IssueDate = estimate.IssueDate,
            ServiceStart = estimate.ServiceStart,
            ServiceEnd = estimate.ServiceEnd,
            PurchaseOrderNumber = estimate.PurchaseOrderNumber,
            Reference = estimate.Reference,
            Notes = estimate.Notes,
            Terms = estimate.Terms,
            Footer = estimate.Footer,
            CustomFields = estimate.CustomFields,
            TemplateId = estimate.TemplateId,
            Culture = estimate.Culture,
            IssuedUtc = estimate.IssuedUtc,
            Status = estimate.Status,
            ExpiryDate = estimate.ExpiryDate,
            DepositPercent = estimate.DepositPercent,
            DepositAmount = estimate.DepositAmount,
            OnAcceptance = estimate.OnAcceptance,
            Acceptance = estimate.Acceptance is { } acceptance ? new EstimateAcceptance { Name = acceptance.Name, AcceptedUtc = acceptance.AcceptedUtc, TermsShown = acceptance.TermsShown } : null,
            Signature = estimate.Signature,
            DeclineReason = estimate.DeclineReason,
            SentUtc = estimate.SentUtc,
            ClosedUtc = estimate.ClosedUtc,
            Revision = estimate.Revision,
            BaseNumber = estimate.BaseNumber,
            RecurringTotals = estimate.RecurringTotals,
            MonthlyRecurringTotal = estimate.MonthlyRecurringTotal,
        };
    }

    private static DocumentLine CopyLine(DocumentLine line)
        => new()
        {
            Id = line.Id,
            Kind = line.Kind,
            ProductId = line.ProductId,
            Sku = line.Sku,
            Name = line.Name,
            Description = line.Description,
            Quantity = line.Quantity,
            Unit = line.Unit,
            UnitPrice = line.UnitPrice,
            DiscountPercent = line.DiscountPercent,
            DiscountAmount = line.DiscountAmount,
            TaxCategoryCode = line.TaxCategoryCode,
            Taxes = line.Taxes,
            TaxTreatment = line.TaxTreatment,
            TaxTreatmentReason = line.TaxTreatmentReason,
            ServiceStart = line.ServiceStart,
            ServiceEnd = line.ServiceEnd,
            Net = line.Net,
            DocumentDiscount = line.DocumentDiscount,
            TaxAmount = line.TaxAmount,
            Total = line.Total,
            EstimateOptions = line.EstimateOptions is { } options
                ? new EstimateLineOptions
                {
                    Optional = options.Optional,
                    Selected = options.Selected,
                    Recurrence = options.Recurrence,
                }
                : null,
        };
}

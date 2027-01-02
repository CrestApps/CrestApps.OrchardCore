using CrestApps.OrchardCore.Invoicing.Models;
using OrchardCore;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Copies the parts of an estimate to its revision or to an invoice, so the two never share one.
/// </summary>
internal static class EstimateCopies
{
    /// <summary>
    /// Copies a party.
    /// </summary>
    /// <param name="party">The party, or <see langword="null"/>.</param>
    /// <returns>A new party.</returns>
    public static DocumentParty CopyParty(DocumentParty party)
        => party is null ? new DocumentParty() : new DocumentParty
        {
            Party = party.Party,
            Contact = party.Contact,
            ContactOnlyReceives = party.ContactOnlyReceives,
            ShippingAddress = party.ShippingAddress,
            TaxId = party.TaxId,
            TaxTreatment = party.TaxTreatment,
            ExemptionReason = party.ExemptionReason,
            CopyTo = [.. party.CopyTo ?? []],
        };

    /// <summary>
    /// Copies a line.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="keepId">Whether it is the same line, as on a revision; an invoice line names the estimate line it came from.</param>
    /// <returns>A new line.</returns>
    public static DocumentLine CopyLine(DocumentLine line, bool keepId)
        => new()
        {
            Id = keepId ? line.Id : IdGenerator.GenerateId(),
            Kind = keepId || line.Kind != DocumentLineKind.Labor ? line.Kind : DocumentLineKind.Time,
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
            Taxes = [.. line.Taxes ?? []],
            TaxTreatment = line.TaxTreatment,
            TaxTreatmentReason = line.TaxTreatmentReason,
            ServiceStart = line.ServiceStart,
            ServiceEnd = line.ServiceEnd,
            SourceType = keepId ? line.SourceType : InvoicingConstants.EstimateReferenceType,
            SourceId = keepId ? line.SourceId : line.Id,

            // A revision keeps what the estimate says of the line; an invoice keeps none of it, and bills labor as time.
            EstimateOptions = keepId ? CopyOptions(line.EstimateOptions) : null,
        };

    /// <summary>
    /// Copies a charge. The calculator writes on the charges it is given.
    /// </summary>
    /// <param name="charge">The charge, or <see langword="null"/>.</param>
    /// <returns>A new charge.</returns>
    public static DocumentCharge CopyCharge(DocumentCharge charge)
        => charge is null ? null : new()
        {
            Id = charge.Id,
            Kind = charge.Kind,
            Name = charge.Name,
            Percent = charge.Percent,
            Amount = charge.Amount,
            TaxCategoryCode = charge.TaxCategoryCode,
            Taxes = [.. charge.Taxes ?? []],
            TaxTreatment = charge.TaxTreatment,
            TaxTreatmentReason = charge.TaxTreatmentReason,
            Net = charge.Net,
            TaxAmount = charge.TaxAmount,
        };

    private static EstimateLineOptions CopyOptions(EstimateLineOptions options)
        => options is null ? null : new EstimateLineOptions
        {
            Optional = options.Optional,
            Selected = options.Selected,
            Recurrence = options.Recurrence is null ? null : new EstimateRecurrence { Frequency = options.Recurrence.Frequency, TermMonths = options.Recurrence.TermMonths, IsCounted = options.Recurrence.IsCounted },
            WorkRoleId = options.WorkRoleId,
            TimeStageId = options.TimeStageId,
            RatedUnitPrice = options.RatedUnitPrice,
            RateCardId = options.RateCardId,
            UnitCost = options.UnitCost,
            ConversionTarget = options.ConversionTarget,
        };
}

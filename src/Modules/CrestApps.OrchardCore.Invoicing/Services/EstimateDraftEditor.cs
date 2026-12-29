using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Moves a draft estimate to and from the editor's plain form, with the lines handled as the invoice editor handles them.
/// </summary>
internal static class EstimateDraftEditor
{
    /// <summary>
    /// Fills the editor from a draft; lines are added in the browser.
    /// </summary>
    public static void Build(Estimate estimate, EstimateEditViewModel model)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(model);

        model.ItemId = estimate.ItemId;
        model.BillTo = estimate.BillTo?.Party.IsEmpty == false ? estimate.BillTo.Party.ToString() : null;
        model.ContactName = estimate.BillTo?.Contact?.Name;
        model.ContactEmail = estimate.BillTo?.Contact?.Email;
        model.Currency = estimate.Currency;
        model.IssueDate = estimate.IssueDate;
        model.ExpiryDate = estimate.ExpiryDate;
        model.DepositPercent = estimate.DepositPercent;
        model.DepositAmount = estimate.DepositAmount;
        model.OnAcceptance = estimate.OnAcceptance;
        model.PurchaseOrderNumber = estimate.PurchaseOrderNumber;
        model.Reference = estimate.Reference;
        model.PricesIncludeTax = estimate.PricesIncludeTax;
        model.Notes = estimate.Notes;
        model.Terms = estimate.Terms;
        model.Footer = estimate.Footer;
        model.InternalNote = estimate.InternalNote;
        model.Totals = estimate.Totals;
        model.Taxes = estimate.Taxes ?? [];

        model.RecurringTotals = estimate.RecurringTotals ?? [];

        model.Lines = InvoiceDraftEditor.BuildLines(estimate.Lines);

        for (var i = 0; i < model.Lines.Count && i < estimate.Lines.Count; i++)
        {
            if (estimate.Lines[i]?.EstimateOptions is not { } options)
            {
                continue;
            }

            var row = model.Lines[i];

            row.Optional = options.Optional;
            row.Selected = options.Selected;
            row.Frequency = options.Recurrence?.Frequency;
            row.TermMonths = options.Recurrence?.TermMonths;
            row.IsCounted = options.Recurrence?.IsCounted ?? false;
            row.WorkRoleId = options.WorkRoleId;
            row.TimeStageId = options.TimeStageId;
            row.UnitCost = options.UnitCost;
            row.ConversionTarget = options.ConversionTarget;
        }
    }

    /// <summary>
    /// Writes what was posted onto the draft. Totals are worked out after, by the calculator. A line's cost is written
    /// only when the person may see costs; otherwise the line keeps the cost it had, unless it sells something else now: the
    /// cost of another product isn't known, and a line without a cost needs approval instead of passing on the old margin.
    /// </summary>
    public static void Apply(EstimateEditViewModel model, Estimate estimate, bool canSeeCost = false)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(estimate);

        estimate.BillTo ??= new DocumentParty();
        estimate.BillTo.Party = PartyRef.TryParse(model.BillTo?.Trim(), out var party) ? party : default;
        if (!string.Equals(estimate.BillTo.Contact?.Email, Clean(model.ContactEmail), StringComparison.OrdinalIgnoreCase))
        {
            // Someone else, whom the store chose to bill.
            estimate.BillTo.ContactOnlyReceives = false;
        }

        estimate.BillTo.Contact = (estimate.BillTo.Contact ?? new ContactInfo()) with
        {
            Name = Clean(model.ContactName),
            Email = Clean(model.ContactEmail),
        };

        estimate.Currency = Clean(model.Currency)?.ToUpperInvariant();
        estimate.IssueDate = model.IssueDate;
        estimate.ExpiryDate = model.ExpiryDate;
        estimate.DepositPercent = model.DepositPercent is > 0m ? model.DepositPercent : null;
        estimate.DepositAmount = model.DepositAmount is > 0m ? model.DepositAmount : null;
        estimate.OnAcceptance = model.OnAcceptance;
        estimate.PurchaseOrderNumber = Clean(model.PurchaseOrderNumber);
        estimate.Reference = Clean(model.Reference);
        estimate.PricesIncludeTax = model.PricesIncludeTax;
        estimate.Notes = Clean(model.Notes);
        estimate.Terms = Clean(model.Terms);
        estimate.Footer = Clean(model.Footer);
        estimate.InternalNote = Clean(model.InternalNote);

        var sold = estimate.Lines
            .Where(line => !string.IsNullOrEmpty(line.Id))
            .ToDictionary(line => line.Id, line => (line.ProductId, line.Sku, line.EstimateOptions?.WorkRoleId), StringComparer.Ordinal);

        InvoiceDraftEditor.ApplyLines(model.Lines, estimate, keepText: false, (row, line) =>
        {
            var sellsSomethingElse = sold.TryGetValue(line.Id, out var before) &&
                !(Same(before.ProductId, line.ProductId) && Same(before.Sku, line.Sku) && Same(before.WorkRoleId, line.Kind == DocumentLineKind.Labor ? row.WorkRoleId : null));

            ApplyOptions(row, line, canSeeCost, sellsSomethingElse);
        });
    }

    // The estimate's own options of a line, kept only where they mean something for the line's kind.
    private static void ApplyOptions(InvoiceLineEditViewModel row, DocumentLine line, bool canSeeCost, bool sellsSomethingElse)
    {
        var saved = line.EstimateOptions;
        var isLabor = line.Kind == DocumentLineKind.Labor;
        var savedCost = sellsSomethingElse ? null : saved?.UnitCost;
        var cost = canSeeCost ? (row.UnitCost is >= 0m ? row.UnitCost : null) : savedCost;

        var options = new EstimateLineOptions
        {
            Optional = row.Optional,
            Selected = !row.Optional || row.Selected,
            Recurrence = line.Kind != DocumentLineKind.Recurring ? null : new EstimateRecurrence
            {
                Frequency = row.Frequency ?? EstimateRecurringFrequency.Month,
                TermMonths = row.TermMonths is > 0 ? row.TermMonths : null,
                IsCounted = saved?.Recurrence?.IsCounted ?? false,
            },
            WorkRoleId = isLabor ? Clean(row.WorkRoleId) : null,
            TimeStageId = isLabor ? Clean(row.TimeStageId) : null,
            RatedUnitPrice = isLabor ? saved?.RatedUnitPrice : null,
            RateCardId = isLabor ? saved?.RateCardId : null,
            UnitCost = line.HasAmount ? cost : null,
            ConversionTarget = line.Kind == DocumentLineKind.Section ? Clean(row.ConversionTarget) : null,
        };

        line.EstimateOptions = options is { Optional: false, Recurrence: null, WorkRoleId: null, UnitCost: null, ConversionTarget: null } ? null : options;
    }

    private static bool Same(string first, string second)
        => string.Equals(Clean(first), Clean(second), StringComparison.Ordinal);

    private static string Clean(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

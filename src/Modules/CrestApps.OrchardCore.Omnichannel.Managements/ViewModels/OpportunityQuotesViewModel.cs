using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;

/// <summary>
/// The quotes of an opportunity, on its editor.
/// </summary>
public class OpportunityQuotesViewModel
{
    public string OpportunityId { get; set; }

    public IReadOnlyList<Estimate> Quotes { get; set; } = [];

    public string PrimaryQuoteId { get; set; }

    public decimal? OneTimeAmount { get; set; }

    public decimal? RecurringAmount { get; set; }

    public string Currency { get; set; }

    public bool CanCreate { get; set; }
}

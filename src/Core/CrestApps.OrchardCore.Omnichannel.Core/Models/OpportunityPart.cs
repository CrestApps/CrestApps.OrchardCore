using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Omnichannel.Core.Models;

/// <summary>
/// Marks a content type as an opportunity, a deal in progress, and holds the values the pipeline needs. A tenant
/// defines one content type per kind of deal, such as a sales, resell or business opportunity, and each is
/// contained in an account. The stage values are plain properties because the pipeline acts on them; the data a
/// person fills in is kept in content fields of the part, so each gets the standard field editor.
/// </summary>
public sealed class OpportunityPart : ContentPart
{
    /// <summary>
    /// Gets or sets the identifier of the opportunity's <see cref="OpportunityStage"/>.
    /// </summary>
    public string StageId { get; set; }

    /// <summary>
    /// Gets or sets whether the opportunity's stage is closed. It is copied from the stage whenever the opportunity
    /// is saved, so the opportunity index can filter without reading the stage catalog.
    /// </summary>
    public bool IsClosed { get; set; }

    /// <summary>
    /// Gets or sets whether the opportunity's stage is a won stage. It is copied from the stage whenever the
    /// opportunity is saved.
    /// </summary>
    public bool IsWon { get; set; }

    /// <summary>
    /// Gets or sets the chance, from 0 to 100, that the opportunity closes as won.
    /// </summary>
    public int? Probability { get; set; }

    /// <summary>
    /// Gets or sets the expected value of the deal.
    /// </summary>
    public NumericField Amount { get; set; }

    /// <summary>
    /// Gets or sets the date the deal is expected to close.
    /// </summary>
    public DateField CloseDate { get; set; }

    /// <summary>
    /// Gets or sets the user who owns the opportunity.
    /// </summary>
    public UserPickerField Owner { get; set; }

    /// <summary>
    /// Gets or sets the lead source the opportunity came from. It picks one item of the
    /// <see cref="OmnichannelConstants.ContentTypes.LeadSource"/> content type.
    /// </summary>
    public ContentPickerField Source { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the campaign the opportunity came from.
    /// </summary>
    public string CampaignId { get; set; }

    /// <summary>
    /// Gets or sets the opportunity's primary contact.
    /// </summary>
    public ContentPickerField PrimaryContact { get; set; }

    /// <summary>
    /// Gets or sets the content item identifier of the lead this opportunity was created from.
    /// </summary>
    public string ConvertedFromLeadItemId { get; set; }

    /// <summary>
    /// Gets or sets how sure the owner is that the deal closes in its period, for the sales forecast. A closed stage
    /// makes it <see cref="OpportunityForecastCategory.Closed"/>.
    /// </summary>
    public OpportunityForecastCategory ForecastCategory { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the estimate whose amounts the opportunity shows: its accepted quote, else its
    /// newest open one. Kept by Invoicing Estimates.
    /// </summary>
    public string PrimaryQuoteId { get; set; }

    /// <summary>
    /// Gets or sets the one-time total of the primary quote.
    /// </summary>
    public decimal? OneTimeAmount { get; set; }

    /// <summary>
    /// Gets or sets what the recurring lines of the primary quote come to each month.
    /// </summary>
    public decimal? RecurringAmount { get; set; }

    /// <summary>
    /// Gets or sets the currency of the primary quote's amounts.
    /// </summary>
    public string QuoteCurrency { get; set; }
}

/// <summary>
/// How sure the owner of an opportunity is that it closes in its period, for the sales forecast.
/// </summary>
public enum OpportunityForecastCategory
{
    /// <summary>
    /// In the pipeline: possible, not yet likely.
    /// </summary>
    Pipeline = 0,

    /// <summary>
    /// Could close in the period if things go well.
    /// </summary>
    BestCase = 1,

    /// <summary>
    /// Expected to close in the period.
    /// </summary>
    Commit = 2,

    /// <summary>
    /// Won or lost.
    /// </summary>
    Closed = 3,
}

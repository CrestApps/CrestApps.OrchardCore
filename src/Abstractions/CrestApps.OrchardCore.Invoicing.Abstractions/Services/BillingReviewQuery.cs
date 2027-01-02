using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// What the billing review queue lists.
/// </summary>
public sealed class BillingReviewQuery
{
    /// <summary>
    /// Gets or sets the customer, or an empty reference for every customer.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets or sets the agreement, or <see langword="null"/>.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the project, or <see langword="null"/>.
    /// </summary>
    public string ProjectId { get; set; }

    /// <summary>
    /// Gets or sets the source type, such as <c>TimeEntry</c> or <c>Expense</c>; <see cref="ManualSource"/> for the
    /// charges entered by hand; <see langword="null"/> for every source.
    /// </summary>
    public string SourceType { get; set; }

    /// <summary>
    /// Gets or sets the first day, or <see langword="null"/>.
    /// </summary>
    public DateOnly? From { get; set; }

    /// <summary>
    /// Gets or sets the last day, or <see langword="null"/>.
    /// </summary>
    public DateOnly? Through { get; set; }

    /// <summary>
    /// Gets or sets the states to list; empty for every state.
    /// </summary>
    public IReadOnlyCollection<BillableReviewState> States { get; set; } = [];

    /// <summary>
    /// Gets or sets text the customer's name must contain, or <see langword="null"/>.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the only accounts whose items to list, for someone who reviews the billing of the accounts they look
    /// after; <see langword="null"/> for every customer.
    /// </summary>
    public IReadOnlyCollection<string> AccountIds { get; set; }

    /// <summary>
    /// The source type that stands for the charges staff entered by hand, which have none.
    /// </summary>
    public const string ManualSource = "Manual";
}

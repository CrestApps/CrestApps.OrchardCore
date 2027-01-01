namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// An invoice the company still has to make for November.
/// </summary>
/// <param name="Source">The key of the recurring plan or the agreement it comes from.</param>
/// <param name="Account">The key of the account it bills.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="Date">The day it is for: the day of the plan's run, or the last day of the agreement's period.</param>
/// <param name="Total">Its total with tax.</param>
/// <param name="NeedsApproval">Whether someone has to approve it before it is issued.</param>
public sealed record ExpectedInvoice(
    string Source,
    string Account,
    string Currency,
    DateOnly Date,
    decimal Total,
    bool NeedsApproval);

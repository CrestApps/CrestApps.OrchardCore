namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// What is right about one invoice.
/// </summary>
/// <param name="Key">Its key: the one in the tables, <c>plan@date</c> or <c>agreement@date</c> for one a recurring plan or an agreement made, or <c>fee@invoice</c> for a late fee.</param>
/// <param name="Account">The key of the account it bills.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="Status">Where it stands: Draft, PendingApproval, Open, Void or WrittenOff.</param>
/// <param name="Total">Its total with tax.</param>
/// <param name="IssuedOn">The day it was issued on, or <see langword="null"/> when it was not.</param>
/// <param name="DueOn">The day it is due on, or <see langword="null"/> when it was not issued. An invoice paid in parts is due with its last part.</param>
/// <param name="Paid">What was paid.</param>
/// <param name="Credited">What credit notes took off what is owed.</param>
/// <param name="GivenBack">What credit notes gave the customer another way, as credit for later or as money refunded elsewhere, which takes nothing off what is owed.</param>
/// <param name="Due">What is still owed.</param>
/// <param name="LateAmount">The part of it that is late, which for an invoice paid in parts is the late parts.</param>
/// <param name="OwedParts">What is still owed by the day it is due on: one entry, or one for each part that is left of an invoice paid in parts.</param>
/// <param name="ChaseBlocks">Every reason not to chase it. Empty when it may be chased for <paramref name="LateAmount"/>.</param>
public sealed record InvoiceAnswer(
    string Key,
    string Account,
    string Currency,
    string Status,
    decimal Total,
    DateOnly? IssuedOn,
    DateOnly? DueOn,
    decimal Paid,
    decimal Credited,
    decimal GivenBack,
    decimal Due,
    decimal LateAmount,
    IReadOnlyList<(DateOnly DueOn, decimal Amount)> OwedParts,
    IReadOnlyList<ChaseBlock> ChaseBlocks)
{
    /// <summary>
    /// Gets a value indicating whether the customer may be reminded of it.
    /// </summary>
    public bool MayBeChased => ChaseBlocks.Count == 0;
}

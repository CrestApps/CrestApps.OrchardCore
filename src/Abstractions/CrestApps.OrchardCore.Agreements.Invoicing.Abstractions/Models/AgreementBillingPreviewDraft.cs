namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// An invoice an earlier billing of an agreement made and left as a draft.
/// </summary>
/// <param name="InvoiceId">The invoice.</param>
/// <param name="Total">Its amount with its tax.</param>
/// <param name="IsCharged">Whether it is charged to the account's default payment method once it is issued.</param>
/// <param name="NeedsApproval">Whether its total makes it wait for approval before it is issued.</param>
public sealed record AgreementBillingPreviewDraft(string InvoiceId, decimal Total, bool IsCharged, bool NeedsApproval);

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// An issued invoice or credit note, as its index knows it.
/// </summary>
/// <param name="ItemId">The document's id.</param>
/// <param name="IsVoid">Whether it was voided since.</param>
public sealed record IssuedDocument(string ItemId, bool IsVoid);

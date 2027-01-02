namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// An amount that was billed for days that no longer run.
/// </summary>
/// <param name="Description">What was billed.</param>
/// <param name="Amount">The amount too much, above zero and without tax.</param>
public sealed record AgreementBillingPreviewCredit(string Description, decimal Amount);

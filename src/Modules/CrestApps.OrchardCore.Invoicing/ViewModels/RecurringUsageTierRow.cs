namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// One price tier row of a usage charge in the plan's editor.
/// </summary>
/// <param name="ChargeKey">The key of the charge it belongs to.</param>
/// <param name="Key">The row's key in the charge's tiers.</param>
/// <param name="Tier">The tier.</param>
public sealed record RecurringUsageTierRow(string ChargeKey, string Key, UsageTierEditViewModel Tier);

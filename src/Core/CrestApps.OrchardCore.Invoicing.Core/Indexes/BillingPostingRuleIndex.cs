namespace CrestApps.OrchardCore.Invoicing.Core.Indexes;

/// <summary>
/// Indexes a billing posting rule by name, source and whether it runs.
/// </summary>
public sealed class BillingPostingRuleIndex : CrestApps.Core.Data.YesSql.Indexes.CatalogItemIndex
{
    public string Name { get; set; }

    public string SourceType { get; set; }

    public bool Enabled { get; set; }
}

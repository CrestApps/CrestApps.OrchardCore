namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// A site with the money layer, and the layers it needs.
/// </summary>
public sealed class MoneyLayerSite : ReferenceCompanySite
{
    /// <inheritdoc/>
    protected override IReadOnlyList<string> Layers => [ReferenceLayers.Money];
}

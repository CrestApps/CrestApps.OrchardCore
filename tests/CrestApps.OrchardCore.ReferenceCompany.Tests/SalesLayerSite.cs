namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// A site with the sales layer, and the core layer it needs.
/// </summary>
public sealed class SalesLayerSite : ReferenceCompanySite
{
    /// <inheritdoc/>
    protected override IReadOnlyList<string> Layers => [ReferenceLayers.Sales];
}

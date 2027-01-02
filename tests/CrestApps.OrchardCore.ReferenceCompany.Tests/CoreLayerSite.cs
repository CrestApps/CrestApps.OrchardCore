namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// A site with the core layer only.
/// </summary>
public sealed class CoreLayerSite : ReferenceCompanySite
{
    protected override IReadOnlyList<string> Layers => [ReferenceLayers.Core];
}

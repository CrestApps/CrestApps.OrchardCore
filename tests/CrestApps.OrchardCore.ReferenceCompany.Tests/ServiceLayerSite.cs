namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// A site with the service layer, and the layer it needs.
/// </summary>
public sealed class ServiceLayerSite : ReferenceCompanySite
{
    /// <inheritdoc/>
    protected override IReadOnlyList<string> Layers => [ReferenceLayers.Service];
}

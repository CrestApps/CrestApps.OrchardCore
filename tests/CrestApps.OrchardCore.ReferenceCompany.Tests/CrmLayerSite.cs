namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// A site with the crm layer, and the layer it needs.
/// </summary>
public sealed class CrmLayerSite : ReferenceCompanySite
{
    /// <inheritdoc/>
    protected override IReadOnlyList<string> Layers => [ReferenceLayers.Crm];
}

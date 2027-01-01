namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// A site with the people layer, and the layer it needs.
/// </summary>
public sealed class PeopleLayerSite : ReferenceCompanySite
{
    /// <inheritdoc/>
    protected override IReadOnlyList<string> Layers => [ReferenceLayers.People];
}

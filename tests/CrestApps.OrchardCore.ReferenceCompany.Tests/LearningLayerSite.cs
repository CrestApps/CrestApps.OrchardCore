namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// A site with the learning layer, and the layer it needs.
/// </summary>
public sealed class LearningLayerSite : ReferenceCompanySite
{
    /// <inheritdoc/>
    protected override IReadOnlyList<string> Layers => [ReferenceLayers.Learning];
}

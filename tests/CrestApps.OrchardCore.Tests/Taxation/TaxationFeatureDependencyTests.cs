using System.Reflection;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Taxation;
using OrchardCore.Modules.Manifest;

namespace CrestApps.OrchardCore.Tests.Taxation;

/// <summary>
/// The lists of tax registrations, income tax rules, tax forms and tax returns require the <c>list-management-ui</c>
/// script, which only CrestApps Resources defines. Without that feature Orchard Core finds no such script and renders the
/// page without its scripts and styles, so each feature with a list declares the dependency instead of counting on another
/// feature to turn it on.
/// </summary>
public sealed class TaxationFeatureDependencyTests
{
    private static readonly Dictionary<string, FeatureAttribute> _features = typeof(TaxFormsStartup).Assembly
        .GetCustomAttributes<FeatureAttribute>()
        .Where(feature => feature.GetType() == typeof(FeatureAttribute))
        .ToDictionary(feature => feature.Id, StringComparer.Ordinal);

    [Theory]
    [InlineData(TaxationConstants.Feature.Taxation)]
    [InlineData(TaxationConstants.Feature.IncomeTax)]
    [InlineData(TaxationConstants.Feature.TaxForms)]
    public void AFeatureWithAList_DependsOnCrestAppsResources(string featureId)
    {
        Assert.Contains(ResourcesConstants.Feature.Area, _features[featureId].Dependencies);
    }

    [Fact]
    public void TaxReturns_GetsCrestAppsResources_ThroughTheFeaturesItDependsOn()
    {
        Assert.Contains(_features[TaxationConstants.Feature.Returns].Dependencies, dependency =>
            _features.TryGetValue(dependency, out var feature) && feature.Dependencies.Contains(ResourcesConstants.Feature.Area));
    }
}

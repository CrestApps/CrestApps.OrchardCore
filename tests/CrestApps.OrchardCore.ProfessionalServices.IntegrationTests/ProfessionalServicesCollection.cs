namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Shares one <see cref="ProfessionalServicesTestHost"/> between the professional services integration tests. Every test class joins it with
/// <c>[Collection(ProfessionalServicesCollection.Name)]</c> and asks the host for its own tenants, so the tests share the host's start-up
/// cost but never each other's data.
/// </summary>
[CollectionDefinition(Name)]
public sealed class ProfessionalServicesCollection : ICollectionFixture<ProfessionalServicesTestHost>
{
    /// <summary>
    /// The collection name.
    /// </summary>
    public const string Name = "Professional Services";
}

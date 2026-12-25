namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Shares one <see cref="PsaTestHost"/> between the PSA integration tests. Every test class joins it with
/// <c>[Collection(PsaCollection.Name)]</c> and asks the host for its own tenants, so the tests share the host's start-up
/// cost but never each other's data.
/// </summary>
[CollectionDefinition(Name)]
public sealed class PsaCollection : ICollectionFixture<PsaTestHost>
{
    /// <summary>
    /// The collection name.
    /// </summary>
    public const string Name = "PSA";
}

namespace CrestApps.OrchardCore.Banking.IntegrationTests;

/// <summary>
/// The tests that share the Banking host.
/// </summary>
[CollectionDefinition(Name)]
public sealed class BankingSiteCollection : ICollectionFixture<BankingSiteFixture>
{
    /// <summary>
    /// The name of the collection.
    /// </summary>
    public const string Name = "Banking site";
}

namespace CrestApps.OrchardCore.FollowUps.IntegrationTests;

/// <summary>
/// Shares one Follow-ups site between the test classes.
/// </summary>
[CollectionDefinition(Name)]
public sealed class FollowUpsSiteCollection : ICollectionFixture<FollowUpsSiteFixture>
{
    /// <summary>
    /// The name of the collection.
    /// </summary>
    public const string Name = "Follow-ups site";
}

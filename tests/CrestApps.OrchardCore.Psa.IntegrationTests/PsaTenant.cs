namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// A tenant the <see cref="PsaTestHost"/> created and set up for a test.
/// </summary>
/// <param name="Name">The tenant name; its address is the host's address followed by the name in lower case.</param>
/// <param name="Features">The features the test asked for.</param>
public sealed record PsaTenant(string Name, IReadOnlyList<string> Features)
{
    /// <summary>
    /// Gets the tenant's URL prefix.
    /// </summary>
    public string RequestUrlPrefix => Name.ToLowerInvariant();
}

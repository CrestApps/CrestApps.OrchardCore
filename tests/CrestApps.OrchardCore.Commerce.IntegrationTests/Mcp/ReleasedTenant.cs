namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// Kept by a tenant until it shuts down, so a test can tell the shutdown of the tenant its tool released from any other.
/// </summary>
internal sealed class ReleasedTenant
{
    /// <summary>
    /// Gets or sets the text of the call that released the tenant.
    /// </summary>
    public string ReleasedBy { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a module of the tenant fails when the tenant shuts down.
    /// </summary>
    public bool RefusesToStop { get; set; }
}

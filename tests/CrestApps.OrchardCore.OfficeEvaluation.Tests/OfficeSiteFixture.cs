using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// The site the scripted solutions run on, with every layer of the company.
/// </summary>
public sealed class OfficeSiteFixture : IAsyncLifetime
{
    /// <summary>
    /// Gets the site.
    /// </summary>
    public OfficeSite Site { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        // The tests that need the site skip themselves there.
        if (!TestDatabase.IsSqlServer)
        {
            Site = await OfficeSite.StartAsync(typeof(OfficeSiteFixture).Assembly);
        }
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => Site?.DisposeAsync() ?? ValueTask.CompletedTask;
}

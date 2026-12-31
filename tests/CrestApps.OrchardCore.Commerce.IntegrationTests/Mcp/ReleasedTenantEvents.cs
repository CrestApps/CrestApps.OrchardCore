using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// Signals that a tenant a tool released was shut down, which is when a module stops what it runs for the tenant.
/// </summary>
internal sealed class ReleasedTenantEvents : ModularTenantEvents
{
    private readonly ReleasedTenant _tenant;
    private readonly ToolSignals _signals;

    public ReleasedTenantEvents(
        ReleasedTenant tenant,
        ToolSignals signals)
    {
        _tenant = tenant;
        _signals = signals;
    }

    /// <inheritdoc/>
    public override Task TerminatingAsync()
        => _tenant.RefusesToStop ? throw new InvalidOperationException("The tenant's module can't stop.") : Task.CompletedTask;

    /// <inheritdoc/>
    public override Task TerminatedAsync()
    {
        if (_tenant.ReleasedBy is not null)
        {
            _signals.Set($"{_tenant.ReleasedBy}: terminated");
        }

        return Task.CompletedTask;
    }
}

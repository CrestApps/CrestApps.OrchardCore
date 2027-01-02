using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Integrations.Rmm.Portability;

internal sealed class RmmConnectionsDeploymentSource : CatalogDeploymentSource<RmmConnectionsDeploymentStep, RmmConnection>
{
    public RmmConnectionsDeploymentSource(ICatalogManager<RmmConnection> manager)
        : base(RmmRecipeEntries.Connections, manager)
    {
    }
}

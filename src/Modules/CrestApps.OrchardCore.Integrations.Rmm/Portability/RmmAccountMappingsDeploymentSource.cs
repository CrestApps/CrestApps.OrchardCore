using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Integrations.Rmm.Portability;

internal sealed class RmmAccountMappingsDeploymentSource : CatalogDeploymentSource<RmmAccountMappingsDeploymentStep, RmmAccountMapping>
{
    public RmmAccountMappingsDeploymentSource(ICatalogManager<RmmAccountMapping> manager)
        : base(RmmRecipeEntries.Mappings, manager)
    {
    }
}

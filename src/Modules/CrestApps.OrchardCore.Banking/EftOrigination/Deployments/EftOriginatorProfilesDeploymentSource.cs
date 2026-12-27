using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.EftOrigination.Recipes;
using CrestApps.OrchardCore.Core.Deployments;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Deployments;

internal sealed class EftOriginatorProfilesDeploymentSource : NamedCatalogDeploymentSource<EftOriginatorProfilesDeploymentStep, EftOriginatorProfile>
{
    public EftOriginatorProfilesDeploymentSource(INamedCatalogManager<EftOriginatorProfile> manager)
        : base(EftOriginatorProfilesRecipeStep.EntriesName, manager)
    {
    }
}

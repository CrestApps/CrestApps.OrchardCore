using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Recipes;
using CrestApps.OrchardCore.Core.Deployments;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Deployments;

internal sealed class AchOriginatorProfilesDeploymentSource : NamedCatalogDeploymentSource<AchOriginatorProfilesDeploymentStep, AchOriginatorProfile>
{
    public AchOriginatorProfilesDeploymentSource(INamedCatalogManager<AchOriginatorProfile> manager)
        : base(AchOriginatorProfilesRecipeStep.EntriesName, manager)
    {
    }
}

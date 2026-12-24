using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Theming.Core.Services;
using CrestApps.OrchardCore.Theming.Models;

namespace CrestApps.OrchardCore.Theming.Deployments;

internal sealed class ThemeSchemesDeploymentSource : NamedCatalogDeploymentSource<ThemeSchemesDeploymentStep, ThemeScheme>
{
    public ThemeSchemesDeploymentSource(INamedCatalogManager<ThemeScheme> manager)
        : base(ThemeSchemesDeploymentStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<ThemeScheme> Order(IEnumerable<ThemeScheme> entries)
        => ThemeSchemeCatalog.Order(entries);
}

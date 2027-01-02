using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Projects.Templates;

/// <summary>
/// Exports every project template.
/// </summary>
public sealed class ProjectTemplatesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ProjectTemplatesDeploymentStep>("Projects");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ProjectTemplatesDeploymentStep>("Project templates");

    /// <inheritdoc/>
    public static string Name => ProjectsConstants.RecipeSteps.ProjectTemplates;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}

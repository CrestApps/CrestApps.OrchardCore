using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Recipes;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Rates.Deployments;

/// <summary>
/// Exports every work role.
/// </summary>
public sealed class WorkRolesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<WorkRolesDeploymentStep>("Rates");
    private static readonly LocalizationSource _title = LocalizationSource.Create<WorkRolesDeploymentStep>("Work roles");

    /// <inheritdoc/>
    public override string Name => RatesConstants.RecipeSteps.WorkRoles;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every work role into a deployment plan's recipe.
/// </summary>
internal sealed class WorkRolesDeploymentSource : CatalogDeploymentSource<WorkRolesDeploymentStep, WorkRole>
{
    public WorkRolesDeploymentSource(IWorkRoleManager manager)
        : base(WorkRolesRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Describes the work roles deployment step.
/// </summary>
internal sealed class WorkRolesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(WorkRolesDeploymentStep);

    protected override string DisplayText => "Work roles";

    protected override string Description => "Exports every work role.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

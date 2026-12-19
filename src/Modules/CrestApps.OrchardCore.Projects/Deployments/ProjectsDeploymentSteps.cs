using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Exports every project, with its phases, team, budget lines and baselines.
/// </summary>
public sealed class ProjectsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ProjectsDeploymentStep>("Projects");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ProjectsDeploymentStep>("Projects");

    /// <inheritdoc/>
    public override string Name => ProjectsConstants.RecipeSteps.Projects;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Exports every project task and milestone.
/// </summary>
public sealed class ProjectTasksDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ProjectTasksDeploymentStep>("Projects");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ProjectTasksDeploymentStep>("Project tasks");

    /// <inheritdoc/>
    public override string Name => ProjectsConstants.RecipeSteps.ProjectTasks;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Exports every project type.
/// </summary>
public sealed class ProjectTypesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ProjectTypesDeploymentStep>("Projects");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ProjectTypesDeploymentStep>("Project types");

    /// <inheritdoc/>
    public override string Name => ProjectsConstants.RecipeSteps.ProjectTypes;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every project into a deployment plan's recipe.
/// </summary>
internal sealed class ProjectsDeploymentSource : CatalogDeploymentSource<ProjectsDeploymentStep, Project>
{
    public ProjectsDeploymentSource(ICatalogManager<Project> manager)
        : base(ProjectsRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Writes every project task into a deployment plan's recipe, in project and task order, so predecessors come first.
/// </summary>
internal sealed class ProjectTasksDeploymentSource : CatalogDeploymentSource<ProjectTasksDeploymentStep, ProjectTask>
{
    public ProjectTasksDeploymentSource(ICatalogManager<ProjectTask> manager)
        : base(ProjectTasksRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<ProjectTask> Order(IEnumerable<ProjectTask> entries)
        => entries.OrderBy(task => task.ProjectId, StringComparer.Ordinal).ThenBy(task => task.Order);
}

/// <summary>
/// Writes every project type into a deployment plan's recipe.
/// </summary>
internal sealed class ProjectTypesDeploymentSource : CatalogDeploymentSource<ProjectTypesDeploymentStep, ProjectType>
{
    public ProjectTypesDeploymentSource(ICatalogManager<ProjectType> manager)
        : base(ProjectTypesRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Describes the projects deployment step.
/// </summary>
internal sealed class ProjectsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ProjectsDeploymentStep);

    protected override string DisplayText => "Projects";

    protected override string Description => "Exports every project, with its phases, team, budget lines and baselines.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

/// <summary>
/// Describes the project tasks deployment step.
/// </summary>
internal sealed class ProjectTasksDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ProjectTasksDeploymentStep);

    protected override string DisplayText => "Project tasks";

    protected override string Description => "Exports every project task and milestone.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

/// <summary>
/// Describes the project types deployment step.
/// </summary>
internal sealed class ProjectTypesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ProjectTypesDeploymentStep);

    protected override string DisplayText => "Project types";

    protected override string Description => "Exports every project type.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

/// <summary>
/// Exports every change order.
/// </summary>
public sealed class ChangeOrdersDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ChangeOrdersDeploymentStep>("Projects");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ChangeOrdersDeploymentStep>("Change orders");

    /// <inheritdoc/>
    public override string Name => ProjectsConstants.RecipeSteps.ChangeOrders;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every change order into a deployment plan's recipe.
/// </summary>
internal sealed class ChangeOrdersDeploymentSource : CatalogDeploymentSource<ChangeOrdersDeploymentStep, ChangeOrder>
{
    public ChangeOrdersDeploymentSource(ICatalogManager<ChangeOrder> manager)
        : base(ChangeOrdersRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Describes the change orders deployment step.
/// </summary>
internal sealed class ChangeOrdersDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ChangeOrdersDeploymentStep);

    protected override string DisplayText => "Change orders";

    protected override string Description => "Exports every change order.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

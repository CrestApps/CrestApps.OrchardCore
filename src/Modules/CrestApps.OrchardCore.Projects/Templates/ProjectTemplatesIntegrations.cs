using System.Text.Json.Nodes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Recipes;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Projects.Workflows;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Deployment;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Projects.Templates;

/// <summary>
/// Adds Project Templates to the Projects menu.
/// </summary>
public sealed class ProjectTemplatesAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTemplatesAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProjectTemplatesAdminMenu(IStringLocalizer<ProjectTemplatesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Projects"], projects => projects
            .Add(S["Project templates"], S["Project templates"].PrefixPosition("9"), templates => templates
                .Id("projectTemplates")
                .Action("Index", "ProjectTemplates", ProjectsConstants.Features.Projects)
                .Permission(ProjectsPermissions.ManageProjectTemplates)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Turns the labor section of an accepted estimate into a project (plan M10, M11): from the template named like the
/// section when there is one, else one task per labor line with its work role and hours, and the labor at cost as the
/// budget. Invoicing runs it once per estimate and section.
/// </summary>
internal sealed class ProjectEstimateConversionTarget : IEstimateConversionTarget
{
    private readonly ICatalogManager<Project> _projects;
    private readonly ProjectTemplateStore _templates;
    private readonly ProjectTemplateService _templateService;
    private readonly ProjectDrafts _drafts;
    private readonly ProjectStore _store;
    private readonly ILocalClock _localClock;

    public ProjectEstimateConversionTarget(
        ICatalogManager<Project> projects,
        ProjectTemplateStore templates,
        ProjectTemplateService templateService,
        ProjectDrafts drafts,
        ProjectStore store,
        ILocalClock localClock)
    {
        _projects = projects;
        _templates = templates;
        _templateService = templateService;
        _drafts = drafts;
        _store = store;
        _localClock = localClock;
    }

    public string Name => ProjectsConstants.RecordKinds.Project;

    public bool CanConvert(Estimate estimate, EstimateSection section)
        => section is not null && LaborLines(section).Count > 0;

    public async Task<string> ConvertAsync(Estimate estimate, EstimateSection section, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        if (!CanConvert(estimate, section))
        {
            return null;
        }

        // Invoicing converts a section once; a project already made from this estimate's section is never made again. The
        // section is known by its id: two sections can have the same title, such as one installation per site.
        var existing = (await _store.ListByEstimateAsync(estimate.ItemId, cancellationToken))
            .FirstOrDefault(project => string.Equals(project.EstimateSectionId, section.Id, StringComparison.Ordinal));

        if (existing is not null)
        {
            return ProjectsConstants.RecordKinds.Project + ":" + existing.ItemId;
        }

        var lines = LaborLines(section);
        var project = await _projects.NewAsync(cancellationToken: cancellationToken);

        project.Name = string.IsNullOrWhiteSpace(section.Title) ? $"Project from estimate {estimate.Number}" : $"{section.Title} ({estimate.Number})";
        project.Description = $"From estimate {estimate.Number}, section {section.Title ?? section.Id}.";
        project.AccountId = estimate.BillTo?.Party is { Kind: PartyKinds.Account, IsEmpty: false } party ? party.Id : null;
        project.EstimateId = estimate.ItemId;
        project.EstimateSectionId = section.Id;

        // The customer accepted a price for this labor, which the estimate's invoice bills: its time isn't billed again.
        project.BillingMethod = ProjectBillingMethod.FixedPrice;
        project.Currency = estimate.Currency;
        project.StartDate = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        project.BudgetLines = [.. lines.Select(line => new ProjectBudgetLine
        {
            Id = IdGenerator.GenerateId(),
            Category = ProjectCostCategory.Labor,
            Description = line.Name,
            Hours = line.Quantity,
            Amount = CurrencyScale.Round(line.Quantity * (line.EstimateOptions?.UnitCost ?? 0m), estimate.Currency),
        })];

        // The conversion runs in Invoicing's unit of work: nothing here commits (a commit would detach the estimate it
        // saves after), and the schedule is worked out once the conversion is saved.
        var template = (await _templates.ListActiveAsync(cancellationToken))
            .FirstOrDefault(candidate => string.Equals(candidate.Name, section.Title, StringComparison.OrdinalIgnoreCase));
        var created = template is not null
            ? await _templateService.CreateUncommittedAsync(template.ItemId, project, cancellationToken)
            : await _drafts.CreateAsync(project, [.. lines.Select(line => new ProjectTask
            {
                Title = line.Name,
                WorkRoleId = line.EstimateOptions?.WorkRoleId,
                DurationMinutes = Math.Max(1, (int)Math.Round(line.Quantity * 60m, MidpointRounding.AwayFromZero)),
                EstimateMinutes = (int)Math.Round(line.Quantity * 60m, MidpointRounding.AwayFromZero),
                RemainingMinutes = (int)Math.Round(line.Quantity * 60m, MidpointRounding.AwayFromZero),
            })], cancellationToken);

        if (!created.Succeeded)
        {
            return null;
        }

        var projectId = project.ItemId;

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IProjectScheduleService>().RecalculateAsync(projectId));

        return ProjectsConstants.RecordKinds.Project + ":" + project.ItemId;
    }

    internal static List<DocumentLine> LaborLines(EstimateSection section)
        => [.. section.IncludedLines.Where(line => line.Kind == DocumentLineKind.Labor && line.Quantity > 0)];
}

/// <summary>Starts when a project template is added, changed or removed. Input: ProjectTemplateId, Name, Active, Change.</summary>
public sealed class ProjectTemplateChangedEvent(IStringLocalizer<ProjectTemplateChangedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTemplateChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Template Changed"];
}

/// <summary>
/// Creates a project from a template.
/// </summary>
public sealed class CreateProjectFromTemplateTask : ProjectsTaskActivity<CreateProjectFromTemplateTask>
{
    private readonly ICatalog<ProjectTemplate> _templates;
    private readonly ICatalogManager<Project> _projects;
    private readonly IProjectTemplateService _service;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreateProjectFromTemplateTask"/> class.
    /// </summary>
    public CreateProjectFromTemplateTask(ICatalog<ProjectTemplate> templates, ICatalogManager<Project> projects, IProjectTemplateService service, ILocalClock localClock, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<CreateProjectFromTemplateTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _templates = templates;
        _projects = projects;
        _service = service;
        _localClock = localClock;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Create Project From Template"];

    /// <summary>Gets or sets the template, by id or name (Liquid).</summary>
    public string Template
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the new project's name (Liquid).</summary>
    public string ProjectName
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the account the project is for (Liquid).</summary>
    public string Account
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the start day, yyyy-MM-dd (Liquid).</summary>
    public string StartDate
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var key = await EvaluateAsync(Template, workflowContext);
        var template = string.IsNullOrEmpty(key)
            ? null
            : await _templates.FindByIdAsync(key) ?? (await _templates.GetAllAsync()).FirstOrDefault(candidate => string.Equals(candidate.Name, key, StringComparison.OrdinalIgnoreCase));

        if (template is null)
        {
            return Outcome("NotFound");
        }

        var project = await _projects.NewAsync();

        project.Name = await EvaluateAsync(ProjectName, workflowContext) ?? template.Name;
        project.AccountId = await EvaluateAsync(Account, workflowContext);
        project.StartDate = DateOnly.TryParse(await EvaluateAsync(StartDate, workflowContext), System.Globalization.CultureInfo.InvariantCulture, out var start) ? start : DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        var result = await _service.CreateProjectAsync(template.ItemId, project);

        workflowContext.LastResult = result.Value?.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}

/// <summary>
/// Turns a project template on or off.
/// </summary>
public sealed class SetProjectTemplateActiveTask : ProjectsTaskActivity<SetProjectTemplateActiveTask>
{
    private readonly ICatalogManager<ProjectTemplate> _templates;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetProjectTemplateActiveTask"/> class.
    /// </summary>
    public SetProjectTemplateActiveTask(ICatalogManager<ProjectTemplate> templates, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SetProjectTemplateActiveTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _templates = templates;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Set Project Template Active"];

    /// <summary>Gets or sets the template, by id or name (Liquid).</summary>
    public string Template
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets whether the template is to be on: true or false (Liquid).</summary>
    public string Active
    {
        get => GetProperty(() => "true");
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var key = await EvaluateAsync(Template, workflowContext);
        var template = string.IsNullOrEmpty(key)
            ? null
            : await _templates.FindByIdAsync(key) ?? (await _templates.GetAllAsync()).FirstOrDefault(candidate => string.Equals(candidate.Name, key, StringComparison.OrdinalIgnoreCase));

        if (template is null)
        {
            return Outcome("NotFound");
        }

        template.Active = !bool.TryParse(await EvaluateAsync(Active, workflowContext), out var active) || active;
        await _templates.UpdateAsync(template);
        workflowContext.LastResult = template.ItemId;

        return Outcome("Done");
    }
}

/// <summary>
/// Starts <see cref="ProjectTemplateChangedEvent"/> after a template is saved or removed.
/// </summary>
internal sealed class ProjectTemplateWorkflowHandler : CatalogEntryHandlerBase<ProjectTemplate>
{
    public override Task CreatedAsync(CreatedContext<ProjectTemplate> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<ProjectTemplate> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<ProjectTemplate> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(ProjectTemplate template, string change)
    {
        ProjectsWorkflowTrigger.Trigger(nameof(ProjectTemplateChangedEvent), new Dictionary<string, object>
        {
            ["ProjectTemplateId"] = template.ItemId,
            ["Name"] = template.Name,
            ["Active"] = template.Active,
            ["Change"] = change,
        }, template.ItemId);

        return Task.CompletedTask;
    }
}

internal sealed class ProjectTemplateChangedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectTemplateChangedEvent);

    protected override string DisplayText => "Project Template Changed";

    protected override string Description => "Starts when a project template is added, changed or removed. Input: ProjectTemplateId, Name, Active and Change (Created, Updated or Deleted).";
}

internal sealed class CreateProjectFromTemplateTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(CreateProjectFromTemplateTask);

    protected override string DisplayText => "Create Project From Template";

    protected override string Description => "Creates a project from a template: its phases, tasks with their work roles, dependencies and budget, then works out its schedule.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Template", Text("The template, by id or name."));
        yield return ("ProjectName", Text("The new project's name; the template's name when empty."));
        yield return ("Account", Text("The account the project is for."));
        yield return ("StartDate", Text("The start day, yyyy-MM-dd."));
    }
}

internal sealed class SetProjectTemplateActiveTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(SetProjectTemplateActiveTask);

    protected override string DisplayText => "Set Project Template Active";

    protected override string Description => "Turns a project template on or off.";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Template", Text("The template, by id or name."));
        yield return ("Active", Text("true to turn the template on, false to turn it off."));
    }
}

/// <summary>
/// Creates or updates project templates, matched by <c>ItemId</c>, else by <c>Name</c>.
/// </summary>
internal sealed class ProjectTemplatesRecipeStep : CatalogRecipeStep<ProjectTemplate>
{
    public const string EntriesName = "ProjectTemplates";

    public ProjectTemplatesRecipeStep(ICatalogManager<ProjectTemplate> manager)
        : base(ProjectsConstants.RecipeSteps.ProjectTemplates, EntriesName, manager)
    {
    }

    protected override async ValueTask<ProjectTemplate> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } template)
        {
            return template;
        }

        return data[nameof(ProjectTemplate.Name)] is JsonValue value && value.TryGetValue<string>(out var name)
            ? (await Manager.GetAllAsync()).FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
            : null;
    }
}

/// <summary>
/// The schema of the <c>ProjectTemplates</c> recipe step.
/// </summary>
internal sealed class ProjectTemplatesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ProjectsConstants.RecipeSteps.ProjectTemplates;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ProjectTemplatesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The template id; omit it to match by name or create one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What projects made from it deliver.")),
                            ("TypeId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The project type of the projects made from it.")),
                            ("BillingMethod", ProjectsRecipeSchemas.Status("How projects made from it are billed.", "TimeAndMaterials", "FixedPrice", "Retainer", "NonBillable")),
                            ("Phases", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(ProjectsRecipeSchemas.Phase()).MaxItems(ProjectsConstants.MaxPhases).Description("The phases.")),
                            ("Tasks", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder()
                                .Type(SchemaValueType.Object)
                                .Properties(
                                    ("Id", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The task's id in the template; dependencies name it.")),
                                    ("PhaseId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The phase, by its id in the template.")),
                                    ("Title", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The title.")),
                                    ("WorkRoleId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The work role the task needs; templates name roles, never people.")),
                                    ("DurationMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("The working minutes it takes; 0 is a milestone.")),
                                    ("EstimateMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("The effort, in minutes.")),
                                    ("BillingTrigger", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the milestone bills its agreement milestone once achieved.")),
                                    ("Dependencies", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(ProjectsRecipeSchemas.Dependency()).Description("The template tasks it depends on.")))
                                .Required("Title")
                                .AdditionalProperties(true)).Description("The tasks.")),
                            ("BudgetLines", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(ProjectsRecipeSchemas.BudgetLine()).Description("The budget.")),
                            ("Active", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the template can be chosen.")))
                        .Required("Name")
                        .AdditionalProperties(true))
                    .Description("The project templates to create or update by id or name.")),
            ],
            [ProjectTemplatesRecipeStep.EntriesName]);
}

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

/// <summary>
/// Writes every project template into a deployment plan's recipe.
/// </summary>
internal sealed class ProjectTemplatesDeploymentSource : CatalogDeploymentSource<ProjectTemplatesDeploymentStep, ProjectTemplate>
{
    public ProjectTemplatesDeploymentSource(ICatalogManager<ProjectTemplate> manager)
        : base(ProjectTemplatesRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// Describes the project templates deployment step.
/// </summary>
internal sealed class ProjectTemplatesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ProjectTemplatesDeploymentStep);

    protected override string DisplayText => "Project templates";

    protected override string Description => "Exports every project template.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

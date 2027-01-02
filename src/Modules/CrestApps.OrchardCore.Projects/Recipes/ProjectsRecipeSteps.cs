using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Projects.Recipes;

/// <summary>
/// Creates or updates projects, with their phases, team, budget lines and baselines, matched by <c>ItemId</c>, else by
/// <c>Number</c>. A project without a number gets the next one.
/// </summary>
internal sealed class ProjectsRecipeStep : CatalogRecipeStep<Project>
{
    public const string EntriesName = "Projects";

    private readonly ProjectStore _store;
    private readonly INumberSeries _numbers;

    public ProjectsRecipeStep(ICatalogManager<Project> manager, ProjectStore store, INumberSeries numbers)
        : base(ProjectsConstants.RecipeSteps.Projects, EntriesName, manager)
    {
        _store = store;
        _numbers = numbers;
    }

    protected override async ValueTask<Project> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } project)
        {
            return project;
        }

        return data[nameof(Project.Number)] is JsonValue value && value.TryGetValue<string>(out var number)
            ? await _store.FindByKeyAsync(number)
            : null;
    }

    protected override async ValueTask CreateAsync(Project entry)
    {
        if (string.IsNullOrEmpty(entry.Number))
        {
            entry.Number = (await _numbers.NextAsync(ProjectsConstants.NumberSeries.Project)).Text;
        }

        await base.CreateAsync(entry);
    }
}

/// <summary>
/// Creates or updates project tasks and milestones, matched by <c>ItemId</c>, else by <c>Number</c>, then works out the
/// schedule of each project the step touched.
/// </summary>
internal sealed class ProjectTasksRecipeStep : CatalogRecipeStep<ProjectTask>
{
    public const string EntriesName = "Tasks";

    private readonly ProjectTaskStore _store;
    private readonly INumberSeries _numbers;
    private readonly IProjectScheduleService _schedule;

    public ProjectTasksRecipeStep(ICatalogManager<ProjectTask> manager, ProjectTaskStore store, INumberSeries numbers, IProjectScheduleService schedule)
        : base(ProjectsConstants.RecipeSteps.ProjectTasks, EntriesName, manager)
    {
        _store = store;
        _numbers = numbers;
        _schedule = schedule;
    }

    protected override async Task HandleAsync(RecipeExecutionContext context)
    {
        await base.HandleAsync(context);

        var projectIds = CatalogRecipeSections.Section(context.Step, EntriesName)
            .Select(token => token[nameof(ProjectTask.ProjectId)] is JsonValue value && value.TryGetValue<string>(out var id) ? id : null)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal);

        foreach (var projectId in projectIds)
        {
            var outcome = await _schedule.RecalculateAsync(projectId);

            if (!outcome.Succeeded && outcome.Error != "not-found")
            {
                context.Errors.Add($"The schedule of the project {projectId} couldn't be worked out: {outcome.Error}.");
            }
        }
    }

    protected override async ValueTask<ProjectTask> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } task)
        {
            return task;
        }

        return data[nameof(ProjectTask.Number)] is JsonValue value && value.TryGetValue<string>(out var number)
            ? await _store.FindByKeyAsync(number)
            : null;
    }

    protected override async ValueTask<ProjectTask> NewEntryAsync(JsonObject data)
    {
        var task = await base.NewEntryAsync(data);

        // As for a task added by hand, all of the estimate is still to do unless the recipe says otherwise. Left at zero, a
        // task nobody started would count as finished in the project's progress.
        if (!data.ContainsKey(nameof(ProjectTask.RemainingMinutes)) && task.Status != ProjectTaskStatus.Completed)
        {
            task.RemainingMinutes = task.EstimateMinutes;
        }

        return task;
    }

    protected override async ValueTask CreateAsync(ProjectTask entry)
    {
        if (string.IsNullOrEmpty(entry.Number))
        {
            entry.Number = (await _numbers.NextAsync(ProjectsConstants.NumberSeries.Task)).Text;
        }

        await base.CreateAsync(entry);
    }
}

/// <summary>
/// Creates or updates project types, matched by <c>ItemId</c>, else by <c>Name</c>.
/// </summary>
internal sealed class ProjectTypesRecipeStep : CatalogRecipeStep<ProjectType>
{
    public const string EntriesName = "ProjectTypes";

    private readonly ProjectTypeStore _store;

    public ProjectTypesRecipeStep(ICatalogManager<ProjectType> manager, ProjectTypeStore store)
        : base(ProjectsConstants.RecipeSteps.ProjectTypes, EntriesName, manager)
    {
        _store = store;
    }

    protected override async ValueTask<ProjectType> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } type)
        {
            return type;
        }

        return data[nameof(ProjectType.Name)] is JsonValue value && value.TryGetValue<string>(out var name)
            ? await _store.FindByNameAsync(name)
            : null;
    }
}

/// <summary>
/// The schemas of the Projects recipe steps.
/// </summary>
internal static class ProjectsRecipeSchemas
{
    public static JsonSchemaBuilder Phase()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Id", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The phase's id, unique within the project.")),
                ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The phase's name.")),
                ("Order", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The order among the phases of the same parent.")),
                ("ParentPhaseId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The phase it sits in.")),
                ("Completed", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the phase is completed.")))
            .Required("Name")
            .AdditionalProperties(true);

    public static JsonSchemaBuilder BudgetLine()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Id", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The line's id, unique within the project.")),
                ("PhaseId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The phase the line is for.")),
                ("Category", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Integer).Description("Labor, Expense, Material or Other.")),
                ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What the line covers.")),
                ("Hours", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("The hours budgeted.")),
                ("Amount", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("The amount budgeted, at cost.")))
            .AdditionalProperties(true);

    public static JsonSchemaBuilder Dependency()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("PredecessorTaskId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The task depended on.")),
                ("Type", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Integer).Description("FinishToStart, StartToStart, FinishToFinish or StartToFinish.")),
                ("LagMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The lag in working minutes; negative is a lead.")))
            .Required("PredecessorTaskId")
            .AdditionalProperties(true);

    public static JsonSchemaBuilder Status(string description, params string[] values)
        => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Integer).Description(description + " One of " + string.Join(", ", values) + ".");
}

/// <summary>
/// The schema of the <c>Projects</c> recipe step.
/// </summary>
internal sealed class ProjectsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ProjectsConstants.RecipeSteps.Projects;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ProjectsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The project id; omit it to match by number or create one.")),
                            ("Number", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The number, such as PRJ-00042; omit it to take the next one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What the project delivers.")),
                            ("TypeId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The project type.")),
                            ("AccountId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The account the project is for.")),
                            ("Status", ProjectsRecipeSchemas.Status("Where the project stands.", "Planning", "Active", "OnHold", "Completed", "Closed", "Cancelled")),
                            ("Health", ProjectsRecipeSchemas.Status("The manager's view.", "Green", "Amber", "Red")),
                            ("StartDate", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The day the work starts, yyyy-MM-dd.")),
                            ("TargetEndDate", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The day the work should be done by, yyyy-MM-dd.")),
                            ("HoursScheduleId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The Business Hours schedule the project works by.")),
                            ("ManagerUserId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The user who manages the project.")),
                            ("Team", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.Object).Properties(
                                ("UserId", new JsonSchemaBuilder().Type(SchemaValueType.String)),
                                ("WorkRoleId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null)))).Description("The people on the project.")),
                            ("AgreementId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The agreement the work is charged to.")),
                            ("Currency", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The currency of the budget, ISO 4217.")),
                            ("BillingMethod", ProjectsRecipeSchemas.Status("How the project is billed.", "TimeAndMaterials", "FixedPrice", "Retainer", "NonBillable")),
                            ("Phases", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(ProjectsRecipeSchemas.Phase()).MaxItems(ProjectsConstants.MaxPhases).Description("The phases, at most 50.")),
                            ("BudgetLines", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(ProjectsRecipeSchemas.BudgetLine()).Description("The budget.")),
                            ("BudgetThresholdPercent", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The share of the budget, in percent, at which observers are told.")),
                            ("Baselines", new JsonSchemaBuilder().Type(SchemaValueType.Array).MaxItems(ProjectsConstants.MaxBaselines).Description("The baselines, at most 10.")))
                        .Required("Name")
                        .AdditionalProperties(true))
                    .Description("The projects to create or update by id or number.")),
            ],
            [ProjectsRecipeStep.EntriesName]);
}

/// <summary>
/// The schema of the <c>ProjectTasks</c> recipe step.
/// </summary>
internal sealed class ProjectTasksRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ProjectsConstants.RecipeSteps.ProjectTasks;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ProjectTasksRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The task id; omit it to match by number or create one.")),
                            ("ProjectId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The project.")),
                            ("PhaseId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The phase the task sits in.")),
                            ("Number", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The number, such as T-00042; omit it to take the next one.")),
                            ("Title", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The title.")),
                            ("Order", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The order in the project.")),
                            ("Status", ProjectsRecipeSchemas.Status("Where the task stands.", "NotStarted", "InProgress", "Blocked", "Completed", "Cancelled")),
                            ("AssigneeUserId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The user the task is assigned to.")),
                            ("WorkRoleId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The work role the task needs.")),
                            ("DurationMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("The working minutes it takes; 0 makes a milestone.")),
                            ("EstimateMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("The effort estimated, in minutes.")),
                            ("RemainingMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("The effort still to do, in minutes; omit it on a new task that is not completed to use the estimate.")),
                            ("RemainingWhenCompletedMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(0).Description("The effort that was still to do when the task was completed, in minutes, which it has again when it is reopened.")),
                            ("Dependencies", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(ProjectsRecipeSchemas.Dependency()).Description("The tasks it depends on.")),
                            ("PinnedStartUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The start it is pinned to, in UTC.")),
                            ("BillingTrigger", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether an achieved milestone bills its agreement milestone.")))
                        .Required("ProjectId", "Title")
                        .AdditionalProperties(true))
                    .Description("The tasks to create or update by id or number. The schedule of each project is worked out again after the step.")),
            ],
            [ProjectTasksRecipeStep.EntriesName]);
}

/// <summary>
/// The schema of the <c>ProjectTypes</c> recipe step.
/// </summary>
internal sealed class ProjectTypesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ProjectsConstants.RecipeSteps.ProjectTypes;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ProjectTypesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The type id; omit it to match by name or create one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What projects of the type are for.")),
                            ("DefaultTemplateId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The template new projects of the type start from.")),
                            ("BillingMethod", ProjectsRecipeSchemas.Status("How new projects of the type are billed.", "TimeAndMaterials", "FixedPrice", "Retainer", "NonBillable")),
                            ("Active", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the type can be chosen.")))
                        .Required("Name")
                        .AdditionalProperties(true))
                    .Description("The project types to create or update by id or name.")),
            ],
            [ProjectTypesRecipeStep.EntriesName]);
}

/// <summary>
/// Creates or updates change orders, matched by <c>ItemId</c>. A change order without a number gets the next one. An
/// imported change order keeps its status; its budget line is part of the project it changed.
/// </summary>
internal sealed class ChangeOrdersRecipeStep : CatalogRecipeStep<ChangeOrder>
{
    public const string EntriesName = "ChangeOrders";

    private readonly INumberSeries _numbers;

    public ChangeOrdersRecipeStep(ICatalogManager<ChangeOrder> manager, INumberSeries numbers)
        : base(ProjectsConstants.RecipeSteps.ChangeOrders, EntriesName, manager)
    {
        _numbers = numbers;
    }

    protected override async ValueTask CreateAsync(ChangeOrder entry)
    {
        if (string.IsNullOrEmpty(entry.Number))
        {
            entry.Number = (await _numbers.NextAsync(ProjectsConstants.NumberSeries.ChangeOrder)).Text;
        }

        await base.CreateAsync(entry);
    }
}

/// <summary>
/// The schema of the <c>ChangeOrders</c> recipe step.
/// </summary>
internal sealed class ChangeOrdersRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => ProjectsConstants.RecipeSteps.ChangeOrders;

    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (ChangeOrdersRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The change order id.")),
                            ("ProjectId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The project.")),
                            ("Number", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The number, such as CO-00042; omit it to take the next one.")),
                            ("Title", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The title.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What changes and why.")),
                            ("PhaseId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The phase the change is for.")),
                            ("Category", ProjectsRecipeSchemas.Status("The budget category.", "Labor", "Expense", "Material", "Other")),
                            ("EffortDeltaMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("The effort the change adds, in minutes.")),
                            ("AmountDelta", new JsonSchemaBuilder().Type(SchemaValueType.Number).Description("The amount the change adds to the budget.")),
                            ("Status", ProjectsRecipeSchemas.Status("Where the change order stands.", "Draft", "Submitted", "Approved", "Rejected", "Applied")))
                        .Required("ProjectId", "Title")
                        .AdditionalProperties(true))
                    .Description("The change orders to create or update by id.")),
            ],
            [ChangeOrdersRecipeStep.EntriesName]);
}

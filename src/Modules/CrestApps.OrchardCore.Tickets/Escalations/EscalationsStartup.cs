using System.Linq.Expressions;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Tickets.Core;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Handlers;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Notifications;
using CrestApps.OrchardCore.Tickets.Recipes;
using CrestApps.OrchardCore.Tickets.Reports.DataSources;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.Workflows;
using Json.Schema;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Recipes.Models;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// Registers the escalation chains of the Tickets feature: the records and their index, the service the service-level
/// monitor starts, the pages under Service Desk &gt; Escalations and the permission.
/// </summary>
public sealed class EscalationsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<TicketEscalationMigrations>()
            .AddIndexProvider<TicketSettingsRecordIndexProvider<TicketEscalationChain, TicketEscalationChainIndex>>();
        services.AddTicketEscalations();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketEscalationChain>, TicketSettingsRecordHandler<TicketEscalationChain>>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketEscalationChain>, TicketEscalationChainHandler>());
        services.AddDisplayDriver<TicketEscalationChain, TicketEscalationChainDisplayDriver>();
        services.AddPermissionProvider<TicketEscalationsPermissionProvider>();
        services.AddNavigationProvider<TicketEscalationsAdminMenu>();
    }
}

/// <summary>
/// Tells the people an escalation step names through Orchard's notifications.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class EscalationNotificationsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<TicketNotificationSender>();
        services.TryAddScoped<ITicketEscalationNotifier, TicketEscalationNotifier>();
    }
}

/// <summary>
/// The escalation chain workflow events and tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class EscalationsWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketEscalationChain>, TicketEscalationChainWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITicketEscalationObserver, TicketEscalationWorkflowObserver>());
        services.AddActivity<TicketEscalationChainCreatedEvent, TicketRecordEventDisplayDriver<TicketEscalationChainCreatedEvent>>();
        services.AddActivity<TicketEscalationChainUpdatedEvent, TicketRecordEventDisplayDriver<TicketEscalationChainUpdatedEvent>>();
        services.AddActivity<TicketEscalationChainDeletedEvent, TicketRecordEventDisplayDriver<TicketEscalationChainDeletedEvent>>();
        services.AddActivity<TicketEscalationStepRunEvent, TicketRecordEventDisplayDriver<TicketEscalationStepRunEvent>>();
        services.AddActivity<SetTicketEscalationChainTask, TicketTaskDisplayDriver<SetTicketEscalationChainTask>>();
        services.AddActivity<RunTicketEscalationTask, TicketTaskDisplayDriver<RunTicketEscalationTask>>();
    }
}

/// <summary>
/// The schemas of the escalation chain workflow activities.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class EscalationsWorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<TicketEscalationChainCreatedEventSchema>()
            .AddWorkflowActivitySchema<TicketEscalationChainUpdatedEventSchema>()
            .AddWorkflowActivitySchema<TicketEscalationChainDeletedEventSchema>()
            .AddWorkflowActivitySchema<TicketEscalationStepRunEventSchema>()
            .AddWorkflowActivitySchema<SetTicketEscalationChainTaskSchema>()
            .AddWorkflowActivitySchema<RunTicketEscalationTaskSchema>();
}

/// <summary>
/// The TicketEscalationChains recipe step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class EscalationsRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddRecipeExecutionStep<TicketEscalationChainsRecipeStep>();
}

/// <summary>
/// The escalation chains deployment step.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class EscalationsDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDeployment<TicketEscalationChainsDeploymentSource, TicketEscalationChainsDeploymentStep, SummaryDeploymentStepDisplayDriver<TicketEscalationChainsDeploymentStep>>();
}

/// <summary>
/// The schemas of the escalation chains recipe and deployment steps.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class EscalationsRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TicketEscalationChainsRecipeStepSchema>();
        services.AddDeploymentStepSchema<TicketEscalationChainsDeploymentStepSchema>();
    }
}

/// <summary>
/// The escalation steps data set of the Tickets data source.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class EscalationsDataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ITicketReportDataSet, TicketEscalationStepsReportDataSet>();
}

/// <summary>
/// Declares the Manage ticket escalation chains permission.
/// </summary>
internal sealed class TicketEscalationsPermissionProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _permissions = [TicketsPermissions.ManageEscalations];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_permissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        => [new PermissionStereotype { Name = OrchardCoreConstants.Roles.Administrator, Permissions = _permissions }];
}

/// <summary>
/// Adds Escalations to the Service Desk menu, beside Desks and Statuses.
/// </summary>
internal sealed class TicketEscalationsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public TicketEscalationsAdminMenu(IStringLocalizer<TicketEscalationsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Service desk"], serviceDesk => serviceDesk
            .Add(S["Escalations"], S["Escalations"].PrefixPosition("3.5"), escalations => escalations
                .Id("ticketEscalations")
                .Action("Index", "TicketEscalationChains", TicketsConstants.Features.Tickets)
                .Permission(TicketsPermissions.ManageEscalations)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Tells the people an escalation step names, through Orchard's notifications, as a service-level notice. Someone who was
/// just told of the same warning or breach (the ticket's assignee or its team, by <see cref="TicketNotificationObserver"/>,
/// or another step) isn't told again.
/// </summary>
internal sealed class TicketEscalationNotifier : ITicketEscalationNotifier
{
    // The monitor tells everyone of one warning or breach in one pass; an older notice was of an earlier one.
    private static readonly TimeSpan _sameEvent = TimeSpan.FromMinutes(5);

    private readonly TicketNotificationSender _sender;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public TicketEscalationNotifier(TicketNotificationSender sender, IClock clock, IStringLocalizer<TicketEscalationNotifier> stringLocalizer)
    {
        _sender = sender;
        _clock = clock;
        S = stringLocalizer;
    }

    public Task<int> NotifyAsync(ContentItem ticket, TicketEscalationStep step, IReadOnlyCollection<string> userIds, bool breached, string metric, CancellationToken cancellationToken = default)
    {
        var since = _clock.UtcNow - _sameEvent;

        return _sender.SendAsync(
            userIds,
            ticket,
            TicketsConstants.NotificationTypes.ServiceLevel,
            title => breached
                ? S["Escalated ({0}): {1} missed its target", step.Name ?? metric, title]
                : S["Escalated ({0}): {1} is close to its target", step.Name ?? metric, title],
            info: info =>
            {
                info.Metric = metric;
                info.Breached = breached;
            },
            skip: notification => notification.CreatedUtc >= since && TicketNotificationSender.IsServiceLevelNotice(notification, metric, breached),
            cancellationToken: cancellationToken);
    }
}

/// <summary>
/// Creates or updates escalation chains, matched by id or name.
/// </summary>
internal sealed class TicketEscalationChainsRecipeStep : CatalogRecipeStep<TicketEscalationChain>
{
    /// <summary>
    /// The name of the step's list of records.
    /// </summary>
    public const string EntriesName = "Chains";

    public TicketEscalationChainsRecipeStep(ICatalogManager<TicketEscalationChain> manager)
        : base(TicketsConstants.RecipeSteps.EscalationChains, EntriesName, manager)
    {
    }

    protected override bool CanImport(JsonObject token, RecipeExecutionContext context)
        => TicketRecipeIds.CanImport(context.Name, token, context);
}

/// <summary>
/// The schema of the <c>TicketEscalationChains</c> recipe step.
/// </summary>
internal sealed class TicketEscalationChainsRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => TicketsConstants.RecipeSteps.EscalationChains;

    protected override JsonSchema CreateSchema()
    {
        var step = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Id", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The step's id; one is given when empty. Tickets keep it once the step ran for a timer.")),
                ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The step's name, written on the ticket's timeline.")),
                ("Trigger", new JsonSchemaBuilder().Enum("Warning", "Breach").Description("Whether a target's warning or its breach starts the step.")),
                ("Metric", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("FirstResponse, NextResponse or Resolution; empty for any.")),
                ("NotifyTeamLead", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Tell the leads and managers of the ticket's team.")),
                ("NotifyUserIds", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("User ids to tell.")),
                ("NotifyRoles", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("Roles whose users to tell.")),
                ("ReassignTeamId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The team the ticket moves to, unassigned.")),
                ("RaisePriority", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Raise the ticket's priority to the next higher one.")),
                ("RaiseLevel", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Raise the ticket's escalation level by one.")))
            .AdditionalProperties(true);

        return RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (TicketEscalationChainsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The chain id; omit it to create one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                            ("DeskId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The desk whose tickets it escalates; one chain per desk.")),
                            ("Enabled", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the chain runs.")),
                            ("Steps", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(step).Description("The steps.")),
                            ("Properties", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("More values of the chain, by name.")))
                        .Required("Name")
                        .AdditionalProperties(true))
                    .Description("The escalation chains to create or update by id.")),
            ],
            [TicketEscalationChainsRecipeStep.EntriesName]);
    }
}

/// <summary>
/// Exports every escalation chain.
/// </summary>
public sealed class TicketEscalationChainsDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<TicketEscalationChainsDeploymentStep>("Tickets");
    private static readonly LocalizationSource _title = LocalizationSource.Create<TicketEscalationChainsDeploymentStep>("Ticket escalation chains");

    /// <inheritdoc/>
    public override string Name => TicketsConstants.RecipeSteps.EscalationChains;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every escalation chain into a deployment plan's recipe.
/// </summary>
internal sealed class TicketEscalationChainsDeploymentSource : CatalogDeploymentSource<TicketEscalationChainsDeploymentStep, TicketEscalationChain>
{
    public TicketEscalationChainsDeploymentSource(ICatalogManager<TicketEscalationChain> manager)
        : base(TicketEscalationChainsRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// The schema of the escalation chains deployment step.
/// </summary>
internal sealed class TicketEscalationChainsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(TicketEscalationChainsDeploymentStep);

    protected override string DisplayText => "Ticket escalation chains";

    protected override string Description => "Exports every escalation chain.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

/// <summary>
/// One row per step of an escalation chain, of the Tickets data source: the chain, its desk, what starts the step and
/// what it does. Read by people who manage escalation chains.
/// </summary>
internal sealed class TicketEscalationStepsReportDataSet : IndexedReportDataSet<TicketEscalationChain, TicketEscalationChainIndex, TicketEscalationStepRow>, ITicketReportDataSet
{
    /// <summary>
    /// The data set's technical name.
    /// </summary>
    public const string DataSetName = "TicketEscalationSteps";

    public TicketEscalationStepsReportDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<TicketEscalationStepsReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Ticket escalation steps"], stringLocalizer["One row per step of each desk's escalation chain: what starts it and what it does."]),
            session,
            authorizationService,
            TicketsConstants.CollectionName,
            TicketsPermissions.ManageEscalations)
    {
        var S = stringLocalizer;
        var chain = S["Chain"].Value;
        var step = S["Step"].Value;

        AddField("ChainId", S["Chain ID"], DataFieldType.Text, row => row.Chain.ItemId, chain);
        AddField("ChainName", S["Chain"], DataFieldType.Text, row => row.Chain.Name, chain);
        AddField("DeskId", S["Desk ID"], DataFieldType.Text, row => row.Chain.DeskId, chain);
        AddField("Enabled", S["On"], DataFieldType.Boolean, row => row.Chain.Enabled, chain);
        AddField("StepId", S["Step ID"], DataFieldType.Text, row => row.Step.Id, step).Identifier();
        AddField("StepName", S["Step"], DataFieldType.Text, row => row.Step.Name, step);
        AddField("Position", S["Position"], DataFieldType.Integer, row => row.Position, step);
        AddField("Trigger", S["Started by"], DataFieldType.Text, row => row.Step.Trigger.ToString(), step);
        AddField("Metric", S["Metric"], DataFieldType.Text, row => row.Step.Metric, step);
        AddField("NotifyTeamLead", S["Tells the team lead"], DataFieldType.Boolean, row => row.Step.NotifyTeamLead, step);
        AddField("NotifyUsers", S["Users told"], DataFieldType.Integer, row => row.Step.NotifyUserIds?.Count ?? 0, step);
        AddField("NotifyRoles", S["Roles told"], DataFieldType.Text, row => string.Join(", ", row.Step.NotifyRoles ?? []), step);
        AddField("ReassignTeamId", S["Moves to team ID"], DataFieldType.Text, row => row.Step.ReassignTeamId, step);
        AddField("RaisePriority", S["Raises the priority"], DataFieldType.Boolean, row => row.Step.RaisePriority, step);
        AddField("RaiseLevel", S["Raises the level"], DataFieldType.Boolean, row => row.Step.RaiseLevel, step);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IEnumerable<TicketEscalationStepRow> GetRows(TicketEscalationChain document)
        => (document.Steps ?? []).Select((step, index) => new TicketEscalationStepRow(document, step, index + 1));

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<TicketEscalationChainIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<TicketEscalationChainIndex, string>>>(StringComparer.Ordinal)
        {
            ["ChainId"] = index => index.ItemId,
        };
}

/// <summary>
/// A step of an escalation chain, as a row of the escalation steps data set.
/// </summary>
/// <param name="Chain">The chain.</param>
/// <param name="Step">The step.</param>
/// <param name="Position">Its position in the chain, from 1.</param>
internal sealed record TicketEscalationStepRow(TicketEscalationChain Chain, TicketEscalationStep Step, int Position);

using System.Linq.Expressions;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Recipes;
using CrestApps.OrchardCore.Tickets.Reports.DataSources;
using Json.Schema;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Deployment;
using OrchardCore.Localization;
using OrchardCore.Recipes.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// Creates or updates recurring ticket schedules, matched by id or name. Each is planned again from its rule on import;
/// the occurrences it handled on the other site come with it, so none is handled twice.
/// </summary>
internal sealed class RecurringTicketSchedulesRecipeStep : CatalogRecipeStep<RecurringTicketSchedule>
{
    /// <summary>
    /// The name of the step's list of records.
    /// </summary>
    public const string EntriesName = "Schedules";

    public RecurringTicketSchedulesRecipeStep(ICatalogManager<RecurringTicketSchedule> manager)
        : base(TicketsConstants.RecipeSteps.RecurringSchedules, EntriesName, manager)
    {
    }

    protected override bool CanImport(JsonObject token, RecipeExecutionContext context)
        => TicketRecipeIds.CanImport(context.Name, token, context);
}

/// <summary>
/// The schema of the <c>RecurringTicketSchedules</c> recipe step.
/// </summary>
internal sealed class RecurringTicketSchedulesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => TicketsConstants.RecipeSteps.RecurringSchedules;

    protected override JsonSchema CreateSchema()
    {
        static JsonSchemaBuilder Text(string description)
            => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);

        return RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (RecurringTicketSchedulesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The schedule id; omit it to create one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                            ("TemplateId", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The ticket template each occurrence opens.")),
                            ("RecurrenceRule", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("An RFC 5545 RRULE, such as FREQ=MONTHLY;BYMONTHDAY=1.")),
                            ("StartsOn", new JsonSchemaBuilder().Type(SchemaValueType.String).Format(Formats.Date).Description("The first occurrence's day, yyyy-MM-dd, in the schedule's time zone.")),
                            ("TimeOfDay", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The time of day of every occurrence, HH:mm:ss, in the schedule's time zone.")),
                            ("TimeZoneId", Text("An IANA time zone such as America/New_York; empty uses the site's.")),
                            ("AccountId", Text("The account the tickets are for.")),
                            ("DeskId", Text("The desk; empty uses the template's.")),
                            ("TeamId", Text("The team; empty uses the template's.")),
                            ("AssigneeId", Text("The user id the tickets are assigned to.")),
                            ("LeadDays", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Maximum(365).Description("How many days before each occurrence its ticket opens.")),
                            ("EndRule", new JsonSchemaBuilder().Enum("Never", "OnDate", "AfterOccurrences").Description("When the schedule ends.")),
                            ("EndsOn", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.Date).Description("The last day, with OnDate.")),
                            ("EndAfterOccurrences", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(1).Description("How many occurrences, with AfterOccurrences.")),
                            ("WhenPreviousOpen", new JsonSchemaBuilder().Enum("Create", "Skip").Description("What an occurrence does while the previous ticket is still open.")),
                            ("Enabled", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the schedule opens tickets.")),
                            ("LastOccurrence", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The last occurrence handled, a wall-clock time; none is handled again.")),
                            ("Properties", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("More values of the schedule, by name.")))
                        .Required("Name", "TemplateId", "RecurrenceRule", "StartsOn")
                        .AdditionalProperties(true))
                    .Description("The recurring ticket schedules to create or update by id.")),
            ],
            [RecurringTicketSchedulesRecipeStep.EntriesName]);
    }
}

/// <summary>
/// Exports every recurring ticket schedule.
/// </summary>
public sealed class RecurringTicketSchedulesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<RecurringTicketSchedulesDeploymentStep>("Tickets");
    private static readonly LocalizationSource _title = LocalizationSource.Create<RecurringTicketSchedulesDeploymentStep>("Recurring tickets");

    /// <inheritdoc/>
    public override string Name => TicketsConstants.RecipeSteps.RecurringSchedules;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every recurring ticket schedule into a deployment plan's recipe.
/// </summary>
internal sealed class RecurringTicketSchedulesDeploymentSource : CatalogDeploymentSource<RecurringTicketSchedulesDeploymentStep, RecurringTicketSchedule>
{
    public RecurringTicketSchedulesDeploymentSource(ICatalogManager<RecurringTicketSchedule> manager)
        : base(RecurringTicketSchedulesRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// The schema of the recurring tickets deployment step.
/// </summary>
internal sealed class RecurringTicketSchedulesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(RecurringTicketSchedulesDeploymentStep);

    protected override string DisplayText => "Recurring tickets";

    protected override string Description => "Exports every recurring ticket schedule.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

/// <summary>
/// One row per recurring ticket schedule of the Tickets data source: its template, rule, routing, next and last
/// occurrence, and how many it handled. Read by people who manage recurring tickets.
/// </summary>
internal sealed class RecurringTicketSchedulesReportDataSet : IndexedReportDataSet<RecurringTicketSchedule, RecurringTicketScheduleIndex>, ITicketReportDataSet
{
    /// <summary>
    /// The data set's technical name.
    /// </summary>
    public const string DataSetName = "RecurringTicketSchedules";

    public RecurringTicketSchedulesReportDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<RecurringTicketSchedulesReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Recurring tickets"], stringLocalizer["One row per recurring ticket schedule: its template, repeat rule, routing, next and last occurrence."]),
            session,
            authorizationService,
            TicketsConstants.CollectionName,
            TicketsPermissions.ManageRecurringTickets)
    {
        var S = stringLocalizer;
        var group = S["Schedule"].Value;
        var routing = S["Routing"].Value;

        AddField("ScheduleId", S["Schedule ID"], DataFieldType.Text, record => record.ItemId, group).Identifier();
        AddField("Name", S["Name"], DataFieldType.Text, record => record.Name, group);
        AddField("TemplateId", S["Template ID"], DataFieldType.Text, record => record.TemplateId, group);
        AddField("RecurrenceRule", S["Repeat rule"], DataFieldType.Text, record => record.RecurrenceRule, group);
        AddField("TimeZoneId", S["Time zone"], DataFieldType.Text, record => record.TimeZoneId, group);
        AddField("Enabled", S["On"], DataFieldType.Boolean, record => record.Enabled, group);
        AddField("LeadDays", S["Lead days"], DataFieldType.Integer, record => record.LeadDays, group);
        AddField("EndRule", S["Ends"], DataFieldType.Text, record => record.EndRule.ToString(), group);
        AddField("WhenPreviousOpen", S["While the previous ticket is open"], DataFieldType.Text, record => record.WhenPreviousOpen.ToString(), group);
        AddField("AccountId", S["Account ID"], DataFieldType.Text, record => record.AccountId, routing);
        AddField("DeskId", S["Desk ID"], DataFieldType.Text, record => record.DeskId, routing);
        AddField("TeamId", S["Team ID"], DataFieldType.Text, record => record.TeamId, routing);
        AddField("AssigneeId", S["Assignee ID"], DataFieldType.Text, record => record.AssigneeId, routing);
        AddField("NextOccurrence", S["Next occurrence"], DataFieldType.DateTime, record => record.NextOccurrence, group).Description = S["In the schedule's time zone."].Value;
        AddField("LastOccurrence", S["Last occurrence"], DataFieldType.DateTime, record => record.LastOccurrence, group).Description = S["In the schedule's time zone."].Value;
        AddField("LastTicketId", S["Last ticket ID"], DataFieldType.Text, record => record.LastTicketId, group).Identifier(TicketReportDataSets.Ticket());
        AddField("OccurrenceCount", S["Occurrences handled"], DataFieldType.Integer, record => record.OccurrenceCount, group);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<RecurringTicketScheduleIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<RecurringTicketScheduleIndex, string>>>(StringComparer.Ordinal)
        {
            ["ScheduleId"] = index => index.ItemId,
        };
}

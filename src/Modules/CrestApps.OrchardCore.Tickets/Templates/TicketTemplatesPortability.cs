using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Recipes;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// Creates or updates ticket templates, matched by id or name.
/// </summary>
internal sealed class TicketTemplatesRecipeStep : CatalogRecipeStep<TicketTemplate>
{
    /// <summary>
    /// The name of the step's list of records.
    /// </summary>
    public const string EntriesName = "Templates";

    public TicketTemplatesRecipeStep(ICatalogManager<TicketTemplate> manager)
        : base(TicketsConstants.RecipeSteps.Templates, EntriesName, manager)
    {
    }

    protected override bool CanImport(JsonObject token, RecipeExecutionContext context)
        => TicketRecipeIds.CanImport(context.Name, token, context);
}

/// <summary>
/// The schema of the <c>TicketTemplates</c> recipe step.
/// </summary>
internal sealed class TicketTemplatesRecipeStepSchema : RecipeStepSchemaBase
{
    public override string Name => TicketsConstants.RecipeSteps.Templates;

    protected override JsonSchema CreateSchema()
    {
        static JsonSchemaBuilder Text(string description)
            => new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description(description);

        var child = new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(
                ("Subject", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The child ticket's subject.")),
                ("Body", Text("The child ticket's first message.")),
                ("TicketType", Text("The child's ticket type; empty uses the parent's.")),
                ("TeamId", Text("The child's team id; empty uses the parent's.")),
                ("AssigneeId", Text("The user id of the child's assignee; empty leaves it to assignment.")),
                ("PriorityId", Text("The child's priority id; empty uses the parent's.")),
                ("EstimatedMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(0).Description("The child's estimate, in minutes.")))
            .Required("Subject")
            .AdditionalProperties(true);

        return RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (TicketTemplatesRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The template id; omit it to create one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                            ("Description", Text("What the template is for, shown to agents.")),
                            ("TicketType", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The ticket type (a content type with the ticket part) the template opens.")),
                            ("CategoryId", Text("The category, a term id of the ticket type's category taxonomy.")),
                            ("Subject", Text("The subject of a ticket opened from it.")),
                            ("Body", Text("The first message of a ticket opened from it.")),
                            ("DeskId", Text("The desk id.")),
                            ("TeamId", Text("The team id.")),
                            ("PriorityId", Text("The priority id.")),
                            ("StatusId", Text("The status a ticket moves to once opened (the default stage).")),
                            ("EstimatedMinutes", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(0).Description("The estimate, in minutes.")),
                            ("FieldValues", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("The ticket type's field values, as the content item's JSON holds them.")),
                            ("ChecklistItems", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The checklist, added to each ticket as an internal note.")),
                            ("Children", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(child).Description("The child tickets opened with each ticket.")),
                            ("CreatedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When it was created, in UTC.")),
                            ("ModifiedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Format(Formats.DateTime).Description("When it last changed, in UTC.")),
                            ("Properties", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("More values of the template, by name.")))
                        .Required("Name", "TicketType")
                        .AdditionalProperties(true))
                    .Description("The ticket templates to create or update by id.")),
            ],
            [TicketTemplatesRecipeStep.EntriesName]);
    }
}

/// <summary>
/// Exports every ticket template.
/// </summary>
public sealed class TicketTemplatesDeploymentStep : DeploymentStep
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<TicketTemplatesDeploymentStep>("Tickets");
    private static readonly LocalizationSource _title = LocalizationSource.Create<TicketTemplatesDeploymentStep>("Ticket templates");

    /// <inheritdoc/>
    public override string Name => TicketsConstants.RecipeSteps.Templates;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Category => _category;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource Title => _title;
}

/// <summary>
/// Writes every ticket template into a deployment plan's recipe.
/// </summary>
internal sealed class TicketTemplatesDeploymentSource : CatalogDeploymentSource<TicketTemplatesDeploymentStep, TicketTemplate>
{
    public TicketTemplatesDeploymentSource(ICatalogManager<TicketTemplate> manager)
        : base(TicketTemplatesRecipeStep.EntriesName, manager)
    {
    }
}

/// <summary>
/// The schema of the ticket templates deployment step.
/// </summary>
internal sealed class TicketTemplatesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(TicketTemplatesDeploymentStep);

    protected override string DisplayText => "Ticket templates";

    protected override string Description => "Exports every ticket template.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}

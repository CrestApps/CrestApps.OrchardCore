using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Tickets.Recipes;

/// <summary>
/// The schema of the <c>NewTickets</c> recipe step.
/// </summary>
internal sealed class NewTicketsRecipeStepSchema : RecipeStepSchemaBase
{
    /// <inheritdoc/>
    public override string Name => TicketsConstants.RecipeSteps.NewTickets;

    /// <inheritdoc/>
    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (NewTicketsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("Subject", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The ticket's subject. A ticket of the same account with this subject is left alone.")),
                            ("Body", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What was asked, kept as the first reply.")),
                            ("ContentType", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The ticket type's technical name, such as Incident; empty uses the default ticket type.")),
                            ("Desk", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The desk's name; empty lets the ticket type choose.")),
                            ("Priority", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The priority's name; empty lets the desk choose.")),
                            ("AccountId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The content item id of the account the ticket is for.")),
                            ("RequesterName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The name of the person who asked.")),
                            ("RequesterEmail", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The e-mail address of the person who asked.")),
                            ("AssigneeUserName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The user name of the agent it is assigned to.")),
                            ("Channel", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The channel it came from, such as Portal; empty is Import.")))
                        .Required("Subject")
                        .AdditionalProperties(false))
                    .Description("The tickets to create.")),
            ],
            [NewTicketsRecipeStep.EntriesName]);
}

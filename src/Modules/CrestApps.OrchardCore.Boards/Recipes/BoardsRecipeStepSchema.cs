using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Boards.Recipes;

/// <summary>
/// The schema of the <c>Boards</c> recipe step.
/// </summary>
internal sealed class BoardsRecipeStepSchema : RecipeStepSchemaBase
{
    /// <inheritdoc/>
    public override string Name => BoardsConstants.RecipeStepName;

    /// <inheritdoc/>
    protected override JsonSchema CreateSchema()
        => RecipeStepSchemaBuilders.BuildNamedStep(
            Name,
            [
                (BoardsRecipeStep.EntriesName, new JsonSchemaBuilder()
                    .Type(SchemaValueType.Array)
                    .Items(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            ("ItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The board id; omit it to create one.")),
                            ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The name.")),
                            ("Description", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("What the board is for.")),
                            ("Source", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The kind of records the board shows, such as Ticket; the feature that adds them must be on.")),
                            ("Filter", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("Which records the board shows, in the shape its source reads (for tickets: DeskIds, TeamIds, ContentTypes, PriorityIds, Assignee and Sort).")),
                            ("SwimlaneField", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The field the cards are grouped by in rows, one the source offers (for tickets: Assignee, Priority, Team or Desk); empty for one row.")),
                            ("OwnerUserName", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The user name of the user who keeps a personal board; the user must exist. Empty for a shared board.")),
                            ("SharedWithTeamId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The team a board is shared with; empty shares it with everybody.")),
                            ("Order", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Description("Where the board is listed; lower comes first.")),
                            ("Columns", new JsonSchemaBuilder()
                                .Type(SchemaValueType.Array)
                                .MinItems(1)
                                .MaxItems(20)
                                .Items(new JsonSchemaBuilder()
                                    .Type(SchemaValueType.Object)
                                    .Properties(
                                        ("Id", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The column's id on the board; omit it to have one given.")),
                                        ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).MinLength(1).Description("The column's name.")),
                                        ("StatusIds", new JsonSchemaBuilder().Type(SchemaValueType.Array).MinItems(1).Items(new JsonSchemaBuilder().Type(SchemaValueType.String)).Description("The ids of the source's statuses whose cards the column shows; a status is in one column of a board only.")),
                                        ("DefaultStatusId", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The status a card dropped on the column gets when it has several; empty asks.")),
                                        ("Limit", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(1).Description("The work-in-progress limit: the most cards the column should hold. Moves past it warn; they are never refused.")))
                                    .Required("Name", "StatusIds")
                                    .AdditionalProperties(true))
                                .Description("The columns, from left to right.")))
                        .Required("Name", "Source", "Columns")
                        .AdditionalProperties(true))
                    .Description("The boards to create or update by id.")),
            ],
            [BoardsRecipeStep.EntriesName]);
}

using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Boards.Workflows;

/// <summary>
/// The base of the Boards workflow event schemas.
/// </summary>
internal abstract class BoardEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string Input = " Input: BoardId, BoardName, Source, OwnerId and SharedWithTeamId.";

    protected override string Category => "Boards";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [("Source", WorkflowActivitySchemaBuilders.String("Only boards of this source, such as Ticket; empty for every source."))];
}

internal sealed class BoardCreatedEventSchema : BoardEventSchemaBase
{
    public override string Name => BoardsConstants.WorkflowEvents.BoardCreated;

    protected override string DisplayText => "Board Created";

    protected override string Description => "Starts when a board is created." + Input;
}

internal sealed class BoardUpdatedEventSchema : BoardEventSchemaBase
{
    public override string Name => BoardsConstants.WorkflowEvents.BoardUpdated;

    protected override string DisplayText => "Board Updated";

    protected override string Description => "Starts when a board is changed." + Input;
}

internal sealed class BoardDeletedEventSchema : BoardEventSchemaBase
{
    public override string Name => BoardsConstants.WorkflowEvents.BoardDeleted;

    protected override string DisplayText => "Board Deleted";

    protected override string Description => "Starts when a board is deleted." + Input;
}

internal sealed class BoardCardMovedEventSchema : BoardEventSchemaBase
{
    public override string Name => BoardsConstants.WorkflowEvents.CardMoved;

    protected override string DisplayText => "Board Card Moved";

    protected override string Description => "Starts when a card is moved to another column of a board, after its source moved the record." + Input + " Also CardId, CardNumber, CardTitle, ColumnId, ColumnName, PreviousStatusId, StatusId and UserName.";
}

internal sealed class MoveBoardCardTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    private const string Liquid = " A plain string that supports Liquid.";

    public override string Name => nameof(MoveBoardCardTask);

    protected override string Category => "Boards";

    protected override string DisplayText => "Move Board Card";

    protected override string Description => "Moves a card to a column of a board as the person the workflow runs for, as a drag on the board does: the board's source moves the record through its own rules. Done when it moved, Unchanged when it was already there, Failed otherwise (the reason is the last result).";

    protected override IEnumerable<string> Outcomes => ["Done", "Unchanged", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("BoardId", WorkflowActivitySchemaBuilders.String("The board's id." + Liquid));
        yield return ("CardId", WorkflowActivitySchemaBuilders.String("The record's id in the board's source, such as a ticket's content item id." + Liquid));
        yield return ("Column", WorkflowActivitySchemaBuilders.String("The column's id or name." + Liquid));
        yield return ("StatusId", WorkflowActivitySchemaBuilders.String("The status to move to when the column has several; empty takes the column's default." + Liquid));
    }
}

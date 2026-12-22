using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

/// <summary>
/// The base of the ACH Origination workflow event schemas.
/// </summary>
internal abstract class AchOriginationEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string ReturnInput = " Input: ReturnId, Kind, Status, Code, Action, TraceNumber, Name, Amount, IsDebit, OwnerKind, OwnerId, SourceKind, FileId, DueDate, Note and Actor.";

    protected override string Category => "Banking";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

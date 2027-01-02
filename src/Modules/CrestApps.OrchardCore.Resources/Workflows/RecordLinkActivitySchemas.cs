using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Resources.Workflows;

internal abstract class RecordLinkEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string Input = " Input: LinkId, From, FromKind, FromId, To, ToKind, ToId, Kind and CreatedById.";

    protected override string Category => "Records";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("LinkKind", WorkflowActivitySchemaBuilders.String("Only links of this kind, such as Related or Problem; empty for every kind."));
        yield return ("RecordKind", WorkflowActivitySchemaBuilders.String("Only links where either record is of this kind, such as Ticket; empty for any."));
    }
}

internal sealed class RecordLinkCreatedEventSchema : RecordLinkEventSchemaBase
{
    public override string Name => nameof(RecordLinkCreatedEvent);

    protected override string DisplayText => "Record Link Created";

    protected override string Description => "Starts when a person links two records." + Input;
}

internal sealed class RecordLinkRemovedEventSchema : RecordLinkEventSchemaBase
{
    public override string Name => nameof(RecordLinkRemovedEvent);

    protected override string DisplayText => "Record Link Removed";

    protected override string Description => "Starts when a person removes the link between two records." + Input;
}

internal abstract class RecordLinkTaskSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string Liquid = " A plain string that supports Liquid.";

    protected override string Category => "Records";

    protected override IEnumerable<string> Outcomes => ["Done", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("From", WorkflowActivitySchemaBuilders.String("The first record, written Kind:Id, such as Ticket:4x2a..." + Liquid));
        yield return ("To", WorkflowActivitySchemaBuilders.String("The second record, written Kind:Id." + Liquid));
        yield return ("Kind", WorkflowActivitySchemaBuilders.String("How the first record relates to the second, a registered link kind such as Related." + Liquid));
    }
}

internal sealed class LinkRecordsTaskSchema : RecordLinkTaskSchemaBase
{
    public override string Name => nameof(LinkRecordsTask);

    protected override string DisplayText => "Link Records";

    protected override string Description => "Links two records as the person the workflow runs for, who must be able to view both. Linking them again keeps the one link.";
}

internal sealed class UnlinkRecordsTaskSchema : RecordLinkTaskSchemaBase
{
    public override string Name => nameof(UnlinkRecordsTask);

    protected override string DisplayText => "Unlink Records";

    protected override string Description => "Removes the link between two records with a kind, made in either direction, as the person the workflow runs for.";
}

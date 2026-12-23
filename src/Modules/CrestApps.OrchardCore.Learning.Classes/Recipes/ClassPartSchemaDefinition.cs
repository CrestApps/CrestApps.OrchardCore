using CrestApps.OrchardCore.Learning.Classes.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Scheduling.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Learning.Classes.Recipes;

/// <summary>
/// Describes <see cref="ClassPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class ClassPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ClassPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "A class in a course outline: \"attend a class\". Its dates are dated sessions in Scheduling with this item as their source, and a learner registers in one of them.",
            (nameof(ClassPart.AppointmentTypeId), Text("The Scheduling appointment type the class's sessions use.")),
            (nameof(ClassPart.ResourceIds), TextList("The Scheduling resources (instructors, rooms) new sessions use.")),
            (nameof(ClassPart.Capacity), WholeNumber("How many learners a new session takes.")),
            (nameof(ClassPart.Location), Text("Where new sessions take place.")),
            (nameof(ClassPart.MeetingUrl), Text("The meeting link new sessions use.")),
            (nameof(ClassPart.WaitlistMode), Choice<SchedulingWaitlistMode>("What happens when a place frees up in a full session.")),
            (nameof(ClassPart.MinimumMinutes), WholeNumber("The minutes a partial attendance needs to count as attended; empty means partial attendance never completes the class.", optional: true)));
}

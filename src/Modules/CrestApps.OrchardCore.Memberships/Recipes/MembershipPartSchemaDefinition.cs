using CrestApps.OrchardCore.Memberships.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Memberships.Recipes;

/// <summary>
/// Describes <see cref="MembershipPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class MembershipPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(MembershipPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Makes a product a membership: buying it puts the buyer, and the people it covers, in its roles for its length, so content and features gated by those roles open to them. It can also cover a number of visits, used up one at a time at check-in, such as a 10-visit pack or a drop-in pass.",
            (nameof(MembershipPart.RoleNames), TextList("The roles a member is in.")),
            (nameof(MembershipPart.DurationDays), WholeNumber("How many days one unit lasts, or zero for a membership that doesn't end. Buying more units, or buying again while a member, adds their days.")),
            (nameof(MembershipPart.MaxPeople), WholeNumber("How many people one membership covers, the buyer included: 1 for one person, more for a family or household membership.")),
            (nameof(MembershipPart.Visits), WholeNumber("How many visits one unit covers, or zero for as many as the member likes. A drop-in pass is one visit. Buying more units, or buying again while a member, adds their visits.")),
            (nameof(MembershipPart.ReminderDays), WholeNumber("How many days before a membership ends its buyer is reminded to renew it, or zero for no reminder.")));
}

using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Json.Schema;

namespace CrestApps.OrchardCore.Memberships.Recipes;

/// <summary>
/// Describes the <c>Memberships</c> recipe step to CrestApps Recipes.
/// </summary>
internal sealed class MembershipsRecipeStepSchema : RecordsRecipeStepSchemaBase
{
    public override string Name => MembershipsConstants.Recipes.Memberships;

    protected override string EntriesName => MembershipsStep.EntriesName;

    protected override string Description => "Creates or updates memberships, matched by ItemId, then by member, product and start. The member is named by UserName and must exist on the site. An active membership grants its roles.";

    protected override string EntryDescription => "A member's membership from a membership product.";

    protected override IEnumerable<string> RequiredEntryProperties => ["UserName", "ContentItemId", "StartsUtc"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetEntryProperties()
        =>
        [
            ("UserName", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The member's user name. The user must exist on the site.")),
            ("ContentItemId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The content item id of the membership product.")),
            ("Title", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The membership's title, such as the product's.")),
            ("RoleNames", new JsonSchemaBuilder().Type(SchemaValueType.Array).Description("The roles the membership gives its member while it is active.")),
            ("OrderIds", new JsonSchemaBuilder().Type(SchemaValueType.Array).Description("The orders that bought or renewed the membership.")),
            ("StartsUtc", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("When the membership starts.")),
            ("EndsUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("When the membership ends, or none for one that doesn't.")),
            ("Status", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Integer).Description("The membership's status: Active, Expired or Revoked (or 0, 1, 2).")),
            ("EndedReason", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("Why the membership ended early, such as the order being refunded.")),
            ("CardNumber", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The number on the buyer's member card: 10 characters of A-Z and 2-9 without I and O. A membership without one gets one when its card is first shown.")),
            ("MaxPeople", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(1).Description("How many people the membership covers, the buyer included.")),
            ("Members", new JsonSchemaBuilder().Type(SchemaValueType.Array).Items(new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties(
                    ("MemberId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The member's id within the membership.")),
                    ("Name", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The person's name, shown at check-in.")),
                    ("Party", new JsonSchemaBuilder().Type(SchemaValueType.Object | SchemaValueType.Null).Description("The record the person is, as { Kind, Id }; a user here is put in the roles when the membership is next granted or changed.")),
                    ("CardNumber", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The number on the person's member card.")),
                    ("AddedUtc", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("When the person was added.")))
                .Required("Name"))
                .Description("The people the membership covers besides its buyer, each with their own card.")),
            ("VisitsLeft", new JsonSchemaBuilder().Type(SchemaValueType.Integer | SchemaValueType.Null).Minimum(0).Description("How many visits are left, or none when visits aren't counted.")),
            ("ReminderDays", new JsonSchemaBuilder().Type(SchemaValueType.Integer).Minimum(0).Description("How many days before it ends the buyer is reminded to renew it; 0 for no reminder.")),
            ("ReminderSentUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("When the buyer was reminded to renew it for its current end date.")),
            ("LastVisitUtc", new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("When one of its people last checked in.")),
        ];
}

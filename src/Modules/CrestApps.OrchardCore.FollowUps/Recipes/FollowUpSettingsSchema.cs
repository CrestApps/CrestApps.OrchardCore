using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;

namespace CrestApps.OrchardCore.FollowUps.Recipes;

/// <summary>
/// Describes the <c>FollowUpSettings</c> member of Orchard Core's <c>Settings</c> recipe step to CrestApps Recipes.
/// </summary>
internal sealed class FollowUpSettingsSchema : SiteSettingsSchemaBase
{
    public override string Name => nameof(FollowUpSettings);

    protected override JsonSchemaBuilder BuildSchemaCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Description("The settings of each kind of follow-up (whether it is on, its schedule and its send window; a kind left out uses its defaults) and how long ended follow-ups are kept.")
            .Properties(
                (nameof(FollowUpSettings.RetentionDays), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Integer)
                    .Minimum(0)
                    .Maximum(FollowUpSettings.MaxRetentionDays)
                    .Description("How many days a follow-up is kept after it was completed or canceled; 0 keeps it forever. Defaults to 365.")),
                (nameof(FollowUpSettings.Kinds), new JsonSchemaBuilder()
                    .Type(SchemaValueType.Object)
                    .Description("The settings by the kind's technical name, such as ProposalFollowUp.")
                    .AdditionalProperties(new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(
                            (nameof(FollowUpKindSettings.Enabled), new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether follow-ups of the kind are scheduled and sent. Defaults to true.")),
                            (nameof(FollowUpKindSettings.Offsets), new JsonSchemaBuilder()
                                .Type(SchemaValueType.Array)
                                .Items(new JsonSchemaBuilder().Type(SchemaValueType.String).Description("A time after the start, or before the date for a kind that counts back to one, as days.hours:minutes:seconds, such as 2.00:00:00 for two days."))
                                .Description("When each step is due, counted from the start or back from the date. Always positive. At most 20 steps of up to a year.")),
                            (nameof(FollowUpKindSettings.SendWindow), new JsonSchemaBuilder()
                                .Type(SchemaValueType.Object | SchemaValueType.Null)
                                .Description("When steps may be sent. The times of day are in the site's time zone.")
                                .Properties(
                                    (nameof(FollowUpSendWindow.From), new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The time of day sending starts, such as 09:00:00; midnight when empty.")),
                                    (nameof(FollowUpSendWindow.To), new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The time of day sending stops, such as 17:00:00; the end of the day when empty.")),
                                    (nameof(FollowUpSendWindow.HoursScheduleId), new JsonSchemaBuilder().Type(SchemaValueType.String | SchemaValueType.Null).Description("The id of a Business Hours schedule steps are only sent in, read in its own time zone; none when empty.")))
                                .AdditionalProperties(true)))
                        .AdditionalProperties(true))))
            .AdditionalProperties(true);
}

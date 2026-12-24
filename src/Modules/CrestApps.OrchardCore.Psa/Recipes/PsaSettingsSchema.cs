using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Psa.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Psa.Recipes;

/// <summary>
/// Describes <see cref="PsaSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class PsaSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(PsaSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "The PSA settings.",
            (nameof(PsaSettings.TimeApprovalPeriod), new JsonSchemaBuilder()
                .Type(SchemaValueType.String | SchemaValueType.Integer)
                .Enum(GetPeriods())
                .Description("The period the time of people without a pay schedule is approved for. Defaults to Weekly.")));

    // The periods the editor offers, by name or by number.
    private static JsonNode[] GetPeriods()
        => [
            .. PsaSettings.OfferedPeriods.Select(period => (JsonNode)period.ToString()),
            .. PsaSettings.OfferedPeriods.Select(period => (JsonNode)(int)period),
        ];
}

using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ProfessionalServices.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.ProfessionalServices.Recipes;

/// <summary>
/// Describes <see cref="ProfessionalServicesSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class ProfessionalServicesSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(ProfessionalServicesSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "The professional services settings.",
            (nameof(ProfessionalServicesSettings.TimeApprovalPeriod), new JsonSchemaBuilder()
                .Type(SchemaValueType.String | SchemaValueType.Integer)
                .Enum(GetPeriods())
                .Description("The period the time of people without a pay schedule is approved for. Defaults to Weekly.")));

    // The periods the editor offers, by name or by number.
    private static JsonNode[] GetPeriods()
        => [
            .. ProfessionalServicesSettings.OfferedPeriods.Select(period => (JsonNode)period.ToString()),
            .. ProfessionalServicesSettings.OfferedPeriods.Select(period => (JsonNode)(int)period),
        ];
}

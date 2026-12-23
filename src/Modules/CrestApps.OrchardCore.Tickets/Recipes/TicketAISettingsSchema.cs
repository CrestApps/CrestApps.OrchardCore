using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Tickets.AI;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Tickets.Recipes;

/// <summary>
/// Describes <see cref="TicketAISettings"/> for the Settings recipe step.
/// </summary>
internal sealed class TicketAISettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(TicketAISettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "The service desk's AI settings, used when AI is on.",
            (nameof(TicketAISettings.ReplyProfileId), Text("The chat AI profile that suggests replies to agents and triages tickets on every desk that names no profile of its own; null leaves those desks without an assistant.")));
}

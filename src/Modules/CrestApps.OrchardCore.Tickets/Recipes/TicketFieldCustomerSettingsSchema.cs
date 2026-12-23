using CrestApps.OrchardCore.Tickets.Portal;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Tickets.Recipes;

/// <summary>
/// Describes <see cref="TicketFieldCustomerSettings"/> to CrestApps Recipes.
/// </summary>
internal static class TicketFieldCustomerSettingsSchema
{
    /// <summary>
    /// Builds the schema of the settings.
    /// </summary>
    public static JsonSchemaBuilder Build()
        => Record(
            "Whether customers fill in a field of a ticket type in the portal, in the field's settings. A field is hidden from customers unless it says so, so an internal field on a type customers submit (a root cause, an approved discount) is never theirs to set.",
            (nameof(TicketFieldCustomerSettings.CustomerEditable), Flag("Whether customers fill the field in when they open a request.")));
}

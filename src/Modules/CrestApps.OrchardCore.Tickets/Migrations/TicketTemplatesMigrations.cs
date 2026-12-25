using CrestApps.OrchardCore.Tickets.Core.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// Creates the index of the ticket templates in the service desk's collection.
/// </summary>
internal sealed class TicketTemplatesMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await TicketIndexSchema.CreateSettingsRecordIndexTableAsync<TicketTemplateIndex>(SchemaBuilder, "IDX_TicketTemplate_ItemId");

        return 1;
    }
}

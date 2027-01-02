using CrestApps.OrchardCore.AccountingSync.Core.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.AccountingSync.Migrations;

internal sealed class AccountingSyncMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await AccountingSyncIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}

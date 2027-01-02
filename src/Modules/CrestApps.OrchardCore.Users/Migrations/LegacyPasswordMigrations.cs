using CrestApps.OrchardCore.Users.Core.LegacyPasswords;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Users.Migrations;

/// <summary>
/// Creates the table that says whose password is still the one of another system.
/// </summary>
internal sealed class LegacyPasswordMigrations : DataMigration
{
    public async Task<int> CreateAsync()
    {
        await LegacyPasswordIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}

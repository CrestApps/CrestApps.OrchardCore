using YesSql.Sql;

namespace CrestApps.OrchardCore.Users.Core.LegacyPasswords;

/// <summary>
/// Creates the table of <see cref="LegacyPasswordIndex"/>.
/// </summary>
public static class LegacyPasswordIndexSchema
{
    /// <summary>
    /// Creates the table.
    /// </summary>
    /// <param name="schemaBuilder">The schema builder.</param>
    /// <returns>A task that ends when it is there.</returns>
    public static async Task CreateAsync(ISchemaBuilder schemaBuilder)
    {
        ArgumentNullException.ThrowIfNull(schemaBuilder);

        await schemaBuilder.CreateMapIndexTableAsync<LegacyPasswordIndex>(table => table
            .Column<DateTime>(nameof(LegacyPasswordIndex.ExpiresUtc), column => column.NotNull()));

        await schemaBuilder.AlterIndexTableAsync<LegacyPasswordIndex>(table => table
            .CreateIndex("IDX_LegacyPasswordIndex_Expires", nameof(LegacyPasswordIndex.ExpiresUtc), "DocumentId"));
    }
}

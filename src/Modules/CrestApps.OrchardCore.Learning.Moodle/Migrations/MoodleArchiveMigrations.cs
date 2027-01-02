using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Learning.Moodle.Migrations;

/// <summary>
/// Makes the tables of the archive.
/// </summary>
internal sealed class MoodleArchiveMigrations : DataMigration
{
    /// <summary>
    /// Makes the tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await MoodleArchiveIndexSchema.CreateAsync(SchemaBuilder);

        return 1;
    }
}

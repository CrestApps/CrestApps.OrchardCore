using CrestApps.OrchardCore.MailingLists.Core.Indexes;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.MailingLists.Migrations;

/// <summary>
/// Creates the mailing lists tables (lists, members and the provider outbox). The key the consent addresses are hashed
/// with is CrestApps.Core's, loaded when the tenant starts.
/// </summary>
internal sealed class MailingListsMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public MailingListsMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    /// <summary>
    /// Creates the tables.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await MailingListsIndexSchema.CreateAsync(SchemaBuilder);

        return 3;
    }

    /// <summary>
    /// Adds the column of where members first signed up.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> UpdateFrom1Async()
    {
        await MailingListsIndexSchema.AddSourceNameAsync(SchemaBuilder);

        return 2;
    }

    /// <summary>
    /// Keeps the addresses members already have the way the settings say (hashed by default).
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> UpdateFrom2Async()
    {
        await _steps.RequestAsync(MailingListConsentAddressesStep.StepName);

        return 3;
    }
}

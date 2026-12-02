using CrestApps.OrchardCore.MailingLists.Core.Indexes;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.SensitiveData;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.MailingLists.Migrations;

/// <summary>
/// Creates the mailing lists tables (lists, members and the provider outbox) and the tenant's key of the hashed consent
/// addresses.
/// </summary>
internal sealed class MailingListsMigrations : DataMigration
{
    private readonly IKeyedHasher _hasher;
    private readonly ResumableSteps _steps;

    public MailingListsMigrations(IKeyedHasher hasher, ResumableSteps steps)
    {
        _hasher = hasher;
        _steps = steps;
    }

    /// <summary>
    /// Creates the tables and the key.
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> CreateAsync()
    {
        await MailingListsIndexSchema.CreateAsync(SchemaBuilder);
        await _hasher.EnsureKeyAsync();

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
    /// Makes the key of the hashed consent addresses, and keeps the addresses members already have the way the settings
    /// say (hashed by default).
    /// </summary>
    /// <returns>The version.</returns>
    public async Task<int> UpdateFrom2Async()
    {
        await _hasher.EnsureKeyAsync();
        await _steps.RequestAsync(MailingListConsentAddressesStep.StepName);

        return 3;
    }
}

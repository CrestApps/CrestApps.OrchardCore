using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Migrations;

/// <summary>
/// Creates the time approval index and adds the approval policy time is submitted under.
/// </summary>
internal sealed class TimeApprovalMigrations : DataMigration
{
    private readonly TimeApprovalPolicySeeder _policySeeder;

    public TimeApprovalMigrations(TimeApprovalPolicySeeder policySeeder)
    {
        _policySeeder = policySeeder;
    }

    public async Task<int> CreateAsync()
    {
        await TimeApprovalIndexSchema.CreateAsync(SchemaBuilder);
        await _policySeeder.SeedAsync();

        return 1;
    }
}

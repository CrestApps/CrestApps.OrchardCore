using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Agreements.Migrations;

/// <summary>
/// Creates the agreements' tables, and asks for the steps that write their new shape beside the old one.
/// </summary>
internal sealed class AgreementsMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public AgreementsMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await AgreementsIndexSchema.CreateAsync(SchemaBuilder);

        // A new tenant has no earlier hours; the step finds nothing and records that entitlements can be read.
        await _steps.RequestAsync(AgreementEntitlementsStep.StepName);

        return 5;
    }

    // PSA lane wp06
    public async Task<int> UpdateFrom1Async()
    {
        // Writes each agreement's earlier hours as an entitlement beside them, with a verification report (D-19).
        await _steps.RequestAsync(AgreementEntitlementsStep.StepName);

        return 2;
    }

    // PSA lane wp06
    public async Task<int> UpdateFrom2Async()
    {
        await AgreementsIndexSchema.AddKindAndTypeAsync(SchemaBuilder);

        return 3;
    }

    // PSA lane wp06
    public async Task<int> UpdateFrom3Async()
    {
        await AgreementCoverageIndexSchema.CreateAsync(SchemaBuilder);

        return 4;
    }

    // PSA lane wp06
    public async Task<int> UpdateFrom4Async()
    {
        await AgreementsIndexSchema.AddVersionsAndAmendmentsAsync(SchemaBuilder);

        return 5;
    }
}

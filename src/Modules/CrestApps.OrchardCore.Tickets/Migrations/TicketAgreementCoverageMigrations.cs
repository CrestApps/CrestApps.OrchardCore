using CrestApps.OrchardCore.Tickets.Agreements;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Tickets.Migrations;

/// <summary>
/// Asks for the step that writes agreements' ticket terms as coverage rules (WP06-T05; decision D-19).
/// </summary>
internal sealed class TicketAgreementCoverageMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    public TicketAgreementCoverageMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    public async Task<int> CreateAsync()
    {
        await _steps.RequestAsync(TicketAgreementCoverageStep.StepName);

        return 1;
    }
}

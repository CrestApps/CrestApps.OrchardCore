using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Orders.Migrations;

/// <summary>
/// Asks, once, for the <see cref="UnpaidOrderBudgetsStep"/>, which fills in the budget column that
/// <see cref="OrderMigrations"/> adds. It is a migration of its own so every site asks for it, one whose earlier attempt in
/// a deferred task never finished included.
/// </summary>
internal sealed class UnpaidOrderBudgetsMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnpaidOrderBudgetsMigrations"/> class.
    /// </summary>
    /// <param name="steps">The resumable upgrade steps.</param>
    public UnpaidOrderBudgetsMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    /// <summary>
    /// Asks for the step.
    /// </summary>
    /// <returns>The migration version.</returns>
    public async Task<int> CreateAsync()
    {
        await _steps.RequestAtActivationAsync(UnpaidOrderBudgetsStep.StepName);

        return 1;
    }
}

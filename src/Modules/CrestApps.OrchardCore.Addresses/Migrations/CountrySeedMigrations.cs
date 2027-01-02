using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Addresses.Migrations;

/// <summary>
/// Asks for the step that fills the site's countries. The migrations of every feature enabled together share one
/// transaction, and creating content inside it calls the content handlers of features whose tables don't exist yet: one
/// failing query there rolls back the tables of all of them.
/// </summary>
internal sealed class CountrySeedMigrations : DataMigration
{
    private readonly ResumableSteps _steps;

    /// <summary>
    /// Initializes a new instance of the <see cref="CountrySeedMigrations"/> class.
    /// </summary>
    /// <param name="steps">Asks for the step that creates the countries.</param>
    public CountrySeedMigrations(ResumableSteps steps)
    {
        _steps = steps;
    }

    /// <summary>
    /// Asks for the step that creates and publishes a country content item for every canonical ISO country.
    /// </summary>
    /// <returns>The next migration version number.</returns>
    public async Task<int> CreateAsync()
    {
        await _steps.RequestAsync(CountrySeedStep.StepName);

        // The first run comes right after the migrations are committed, before anyone can use the features enabled with
        // this one. If it fails or the process stops, the step is still pending and the background task runs it again.
        ShellScope.AddDeferredTask(scope => CountrySeedStep.RunNowAsync(scope.ServiceProvider));

        return 1;
    }
}

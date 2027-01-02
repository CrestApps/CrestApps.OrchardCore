using CrestApps.OrchardCore.Banking.AchOrigination;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.EftOrigination;
using CrestApps.OrchardCore.Testing;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Banking.IntegrationTests;

/// <summary>
/// One real Orchard Core host for the Banking suite: the Default tenant with Direct Deposit, ACH Origination, EFT Origination and the
/// features they report to.
/// </summary>
public sealed class BankingSiteFixture : IAsyncLifetime
{
    private static readonly string[] _features =
    [
        "OrchardCore.Recipes",
        "OrchardCore.Deployment",
        "OrchardCore.Workflows",
        "OrchardCore.AuditTrail",
        CrestApps.OrchardCore.Reports.ReportsConstants.Feature,
        BankingConstants.Features.Banking,
        DisbursementsConstants.Features.Disbursements,
        AchOriginationConstants.Features.AchOrigination,
        DisbursementsConstants.Features.DirectDeposit,
        EftOriginationConstants.Features.EftOrigination,
    ];

    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        Host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(BankingSiteFixture).Assembly,
            Name = "banking",

            // The tests run the upgrade step themselves, one group at a time.
            RunBackgroundTasks = false,
        });

        // An array: loose strings would be taken for the administrator's name and password.
        await Host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, _features);
    }

    /// <summary>
    /// Runs an operation in a scope of the Default tenant.
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="operation">The operation.</param>
    /// <returns>The result.</returns>
    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => Host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Runs an operation in a scope of the Default tenant.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>A task.</returns>
    public Task InTenantAsync(Func<IServiceProvider, Task> operation)
        => Host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Host is not null)
        {
            await Host.DisposeAsync();
        }
    }
}

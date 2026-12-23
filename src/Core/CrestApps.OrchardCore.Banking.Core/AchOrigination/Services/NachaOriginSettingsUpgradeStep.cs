using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Moves the bank file settings of every bank account to originator profiles, some accounts at a time. Each run is saved
/// as a whole and looks for what is left, so it can stop anywhere and run again.
/// </summary>
public sealed class NachaOriginSettingsUpgradeStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Banking.NachaOriginSettingsToProfiles";

    private const int BatchSize = 25;

    private readonly IBankAccountManager _bankAccounts;

    /// <summary>
    /// Initializes a new instance of the <see cref="NachaOriginSettingsUpgradeStep"/> class.
    /// </summary>
    /// <param name="bankAccounts">The bank accounts.</param>
    public NachaOriginSettingsUpgradeStep(IBankAccountManager bankAccounts)
    {
        _bankAccounts = bankAccounts;
    }

    /// <inheritdoc />
    public string Name => StepName;

    /// <inheritdoc />
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        // Only the business's own accounts sent files.
        var left = (await _bankAccounts.ListByOwnersAsync([default], cancellationToken)).Where(NachaOriginSettingsUpgrade.IsNeeded).ToList();

        foreach (var account in left.Take(BatchSize))
        {
            // Saving the account moves its settings: the account's upgrade handler does it, as for any other save.
            await _bankAccounts.UpdateAsync(account, cancellationToken: cancellationToken);
        }

        return left.Count <= BatchSize;
    }
}

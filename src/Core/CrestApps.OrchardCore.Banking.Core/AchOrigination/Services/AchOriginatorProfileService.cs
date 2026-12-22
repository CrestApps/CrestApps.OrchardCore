using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Finds the originator profile of a bank account. An account the upgrade has not reached yet is upgraded first, so
/// nothing waits for it.
/// </summary>
public sealed class AchOriginatorProfileService : IAchOriginatorProfileService
{
    private readonly NachaOriginSettingsUpgrade _upgrade;
    private readonly IBankAccountManager _bankAccounts;

    /// <summary>
    /// Initializes a new instance of the <see cref="AchOriginatorProfileService"/> class.
    /// </summary>
    /// <param name="upgrade">The upgrade of settings kept on accounts.</param>
    /// <param name="bankAccounts">The bank accounts.</param>
    public AchOriginatorProfileService(NachaOriginSettingsUpgrade upgrade, IBankAccountManager bankAccounts)
    {
        _upgrade = upgrade;
        _bankAccounts = bankAccounts;
    }

    /// <inheritdoc />
    public async Task<AchOriginatorProfile> FindForAccountAsync(BankAccount account, CancellationToken cancellationToken = default)
        => (await ListForAccountAsync(account, cancellationToken)).FirstOrDefault(profile => profile.IsEnabled);

    /// <inheritdoc />
    public async Task<string> FindEntryDescriptionAsync(BankAccount account, CancellationToken cancellationToken = default)
        => (await ListForAccountAsync(account, cancellationToken))
            .OrderByDescending(profile => profile.IsEnabled)
            .Select(profile => profile.CompanyEntryDescription)
            .FirstOrDefault(description => !string.IsNullOrWhiteSpace(description));

    private async Task<IEnumerable<AchOriginatorProfile>> ListForAccountAsync(BankAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (NachaOriginSettingsUpgrade.IsNeeded(account))
        {
            await _bankAccounts.UpdateAsync(account, cancellationToken: cancellationToken);
        }

        return (await _upgrade.ListProfilesAsync(cancellationToken)).Where(profile => profile.BankAccountId == account.ItemId);
    }
}

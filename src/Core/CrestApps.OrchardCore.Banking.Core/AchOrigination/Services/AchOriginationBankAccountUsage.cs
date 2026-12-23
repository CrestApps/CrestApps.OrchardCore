using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Keeps a bank account an originator sends files from, or an entry was sent to, from being deleted.
/// </summary>
public sealed class AchOriginationBankAccountUsage : IBankAccountUsage
{
    private readonly INamedCatalog<AchOriginatorProfile> _profiles;
    private readonly IAchOriginatedEntryStore _entries;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AchOriginationBankAccountUsage"/> class.
    /// </summary>
    /// <param name="profiles">The profiles.</param>
    /// <param name="entries">The entries.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AchOriginationBankAccountUsage(
        INamedCatalog<AchOriginatorProfile> profiles,
        IAchOriginatedEntryStore entries,
        IStringLocalizer<AchOriginationBankAccountUsage> stringLocalizer)
    {
        _profiles = profiles;
        _entries = entries;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<string> GetUsageAsync(BankAccount account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (string.IsNullOrEmpty(account.ItemId))
        {
            return null;
        }

        if ((await _profiles.GetAllAsync(cancellationToken)).FirstOrDefault(profile => profile.BankAccountId == account.ItemId) is { } used)
        {
            return S["The ACH originator {0} sends files from it.", used.Name];
        }

        return await _entries.UsesBankAccountAsync(account.ItemId, cancellationToken) ? S["An ACH file has an entry for it."] : null;
    }
}

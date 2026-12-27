using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.EftOrigination.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Core.Services;

/// <summary>
/// Keeps a bank account an EFT originator sends files from from being deleted.
/// </summary>
public sealed class EftOriginationBankAccountUsage : IBankAccountUsage
{
    private readonly INamedCatalog<EftOriginatorProfile> _profiles;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EftOriginationBankAccountUsage"/> class.
    /// </summary>
    /// <param name="profiles">The originators.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EftOriginationBankAccountUsage(INamedCatalog<EftOriginatorProfile> profiles, IStringLocalizer<EftOriginationBankAccountUsage> stringLocalizer)
    {
        _profiles = profiles;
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

        var used = (await _profiles.GetAllAsync(cancellationToken))
            .FirstOrDefault(profile => profile.BankAccountId == account.ItemId);

        return used is null
            ? null
            : S["The EFT originator {0} sends files from it.", used.Name];
    }
}

using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Handlers;

/// <summary>
/// Moves the bank file settings an account still carries to an originator profile whenever the account is saved, which
/// covers accounts that older recipes bring in.
/// </summary>
public sealed class NachaOriginSettingsUpgradeHandler : CatalogEntryHandlerBase<BankAccount>
{
    private readonly NachaOriginSettingsUpgrade _upgrade;

    /// <summary>
    /// Initializes a new instance of the <see cref="NachaOriginSettingsUpgradeHandler"/> class.
    /// </summary>
    /// <param name="upgrade">The upgrade.</param>
    public NachaOriginSettingsUpgradeHandler(NachaOriginSettingsUpgrade upgrade)
    {
        _upgrade = upgrade;
    }

    /// <inheritdoc />
    public override Task CreatingAsync(CreatingContext<BankAccount> context, CancellationToken cancellationToken = default)
        => _upgrade.ConvertAsync(context.Model, cancellationToken);

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<BankAccount> context, CancellationToken cancellationToken = default)
        => _upgrade.ConvertAsync(context.Model, cancellationToken);
}

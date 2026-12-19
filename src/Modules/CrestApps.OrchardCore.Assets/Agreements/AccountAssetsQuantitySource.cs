using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Assets.Agreements;

/// <summary>
/// Lets an agreement's recurring line bill per active asset of its account (plan M15).
/// </summary>
[RequireFeatures(AgreementsConstants.Features.Agreements)]
public sealed class AgreementsStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
        => services.AddAdditionQuantitySource<AccountAssetsQuantitySource>();
}

/// <summary>
/// The number of active assets the agreement's account owns, of the asset types that count on agreements
/// (<see cref="AssetType.CountsOnAgreements"/>), read on the billing day: in use, and deployed when the asset tracks its
/// life cycle.
/// </summary>
internal sealed class AccountAssetsQuantitySource : IAdditionQuantitySource
{
    /// <summary>
    /// The source's kind.
    /// </summary>
    public const string SourceKind = "AccountAssets";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<AccountAssetsQuantitySource>("Assets of the account");

    private readonly AssetStore _assets;
    private readonly AssetTypeStore _types;

    public AccountAssetsQuantitySource(AssetStore assets, AssetTypeStore types)
    {
        _assets = assets;
        _types = types;
    }

    public string Kind => SourceKind;

    [JsonIgnore]
    public LocalizationSource DisplayName => _displayName;

    public async Task<decimal?> GetQuantityAsync(Agreement agreement, DateOnly date, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        if (string.IsNullOrEmpty(agreement.AccountId))
        {
            return null;
        }

        var types = (await _types.GetAllAsync(cancellationToken)).Where(type => type.CountsOnAgreements).Select(type => type.ItemId).ToArray();

        return await _assets.CountActiveAsync(AssetOwnerKind.Account, agreement.AccountId, types, cancellationToken);
    }
}

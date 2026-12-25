using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Assets.ContentTransfer;

/// <summary>
/// Imports assets from a file, one row per asset: its name, type, owner account, serial number, maker, model, state,
/// install day and warranty. A row with the asset's id in the previous system (<c>ExternalId</c>) updates the asset
/// imported with that id before, so a file can be imported again; a row without one adds an asset. A row that can't
/// be read or saved fails with its reason.
/// </summary>
internal sealed class AssetsImportTarget : IContentTransferRecordImporter
{
    /// <summary>
    /// The name imports of assets are filed under.
    /// </summary>
    public const string TargetName = "Assets.Asset";

    /// <summary>
    /// The source the external keys of imported assets are kept under.
    /// </summary>
    public const string ImportSource = "Import";

    private const string ExternalIdColumn = "ExternalId";
    private const string NameColumn = "Name";
    private const string TypeColumn = "AssetType";
    private const string AccountColumn = "Account";
    private const string SerialColumn = "SerialNumber";
    private const string ManufacturerColumn = "Manufacturer";
    private const string ModelColumn = "Model";
    private const string StatusColumn = "Status";
    private const string InstallDateColumn = "InstallDate";
    private const string WarrantyEndColumn = "WarrantyEnd";
    private const string WarrantyProviderColumn = "WarrantyProvider";

    private readonly AssetManager _assets;
    private readonly AssetStore _store;
    private readonly AssetTypeManager _types;
    private readonly IPartyDirectory _parties;

    internal readonly IStringLocalizer S;

    public AssetsImportTarget(
        AssetManager assets,
        AssetStore store,
        AssetTypeManager types,
        IPartyDirectory parties,
        IStringLocalizer<AssetsImportTarget> stringLocalizer)
    {
        _assets = assets;
        _store = store;
        _types = types;
        _parties = parties;
        S = stringLocalizer;
    }

    public string Name => TargetName;

    public string DisplayName => S["Assets"];

    public bool IsContentType => false;

    public Task<bool> AuthorizeAsync(ClaimsPrincipal user, IAuthorizationService authorizationService)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);

        return authorizationService.AuthorizeAsync(user, AssetsPermissions.ManageAssets);
    }

    public Task<IReadOnlyCollection<ImportColumn>> GetColumnsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyCollection<ImportColumn>>(
        [
            new ImportColumn
            {
                Name = ExternalIdColumn,
                Description = S["The asset's id in the system you are moving from. A row with an id imported before updates that asset; empty always adds one."],
            },
            new ImportColumn
            {
                Name = NameColumn,
                IsRequired = true,
                Description = S["The asset's name, such as the computer's name."],
            },
            new ImportColumn
            {
                Name = TypeColumn,
                IsRequired = true,
                Description = S["The name of the asset type, which must exist under 'Assets' > 'Asset types'."],
            },
            new ImportColumn
            {
                Name = AccountColumn,
                Description = S["The account that owns the asset, by name or id. Empty makes it one of the business's own assets."],
            },
            new ImportColumn
            {
                Name = SerialColumn,
                Description = S["The serial number."],
            },
            new ImportColumn
            {
                Name = ManufacturerColumn,
                Description = S["Who made it."],
            },
            new ImportColumn
            {
                Name = ModelColumn,
                Description = S["The model."],
            },
            new ImportColumn
            {
                Name = StatusColumn,
                Description = S["The asset's state. Empty is Active."],
                ValidValues = [nameof(AssetStatus.Active), nameof(AssetStatus.InService), nameof(AssetStatus.OutOfService), nameof(AssetStatus.Retired)],
            },
            new ImportColumn
            {
                Name = InstallDateColumn,
                Description = S["The day it was installed, as yyyy-MM-dd."],
            },
            new ImportColumn
            {
                Name = WarrantyEndColumn,
                Description = S["The last day of its warranty, as yyyy-MM-dd."],
            },
            new ImportColumn
            {
                Name = WarrantyProviderColumn,
                Description = S["Who gives the warranty."],
            },
        ]);

    public async Task ImportAsync(ContentTransferImportBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        var types = (await _types.GetAllAsync(cancellationToken)).ToList();

        foreach (var row in batch.Rows.Where(row => !row.Failed))
        {
            var externalId = Value(row, ExternalIdColumn);
            var asset = externalId is null ? null : await _store.FindByExternalKeyAsync(ImportSource, externalId, cancellationToken);
            var isNew = asset is null;

            if (isNew)
            {
                asset = await _assets.NewAsync(cancellationToken: cancellationToken);
            }

            if (await ReadAsync(row, asset, types, cancellationToken) is { } error)
            {
                row.Fail(error, S["Could not be read"]);

                continue;
            }

            if (externalId is not null && !asset.ExternalKeys.Exists(key => key.Source == ImportSource && key.Key == externalId))
            {
                asset.ExternalKeys.Add(new AssetExternalKey { Source = ImportSource, Key = externalId });
            }

            var validation = await _assets.ValidateAsync(asset, cancellationToken);

            if (!validation.Succeeded)
            {
                row.Fail(string.Join(" ", validation.Errors.Select(failure => failure.ErrorMessage)), S["Not imported"]);

                continue;
            }

            if (isNew)
            {
                await _assets.CreateAsync(asset, cancellationToken);
            }
            else
            {
                await _assets.UpdateAsync(asset, cancellationToken: cancellationToken);
            }
        }
    }

    // Reads one row into the asset. Returns why the row can't be read, or null.
    private async Task<string> ReadAsync(ContentTransferImportRow row, Asset asset, List<AssetType> types, CancellationToken cancellationToken)
    {
        if (Value(row, NameColumn) is not { } name)
        {
            return S["Give the asset's name."];
        }

        asset.Name = name;

        var typeName = Value(row, TypeColumn);
        var type = typeName is null ? null : types.FirstOrDefault(candidate => string.Equals(candidate.Name, typeName, StringComparison.OrdinalIgnoreCase));

        if (type is null)
        {
            return typeName is null
                ? S["Give the asset's type."]
                : S["No asset type is named {0}. Add it under 'Assets' > 'Asset types' first.", typeName];
        }

        asset.AssetTypeId = type.ItemId;

        if (Value(row, AccountColumn) is { } account)
        {
            var lookup = await _parties.FindOneAsync(PartyKinds.Account, account, cancellationToken);

            if (!lookup.Found)
            {
                return lookup.Matches == 0
                    ? S["No account is named {0}.", account]
                    : S["More than one account is named {0}: give its id.", account];
            }

            asset.OwnerKind = AssetOwnerKind.Account;
            asset.OwnerId = lookup.Party.Id;
        }
        else
        {
            asset.OwnerKind = AssetOwnerKind.Internal;
            asset.OwnerId = null;
        }

        asset.SerialNumber = Value(row, SerialColumn) ?? asset.SerialNumber;
        asset.Manufacturer = Value(row, ManufacturerColumn) ?? asset.Manufacturer;
        asset.Model = Value(row, ModelColumn) ?? asset.Model;

        if (Value(row, StatusColumn) is { } statusText)
        {
            if (!Enum.TryParse<AssetStatus>(statusText.Replace(" ", string.Empty, StringComparison.Ordinal), ignoreCase: true, out var status) || !Enum.IsDefined(status))
            {
                return S["The state {0} isn't one of Active, InService, OutOfService or Retired.", statusText];
            }

            asset.Status = status;
        }

        if (Value(row, InstallDateColumn) is { } installText)
        {
            if (!TryParseDate(installText, out var installDate))
            {
                return S["The install day {0} isn't a date: write it as yyyy-MM-dd.", installText];
            }

            asset.InstallDate = installDate;
        }

        asset.Warranty ??= new AssetWarranty();

        if (Value(row, WarrantyEndColumn) is { } warrantyText)
        {
            if (!TryParseDate(warrantyText, out var warrantyEnd))
            {
                return S["The warranty's last day {0} isn't a date: write it as yyyy-MM-dd.", warrantyText];
            }

            asset.Warranty.EndDate = warrantyEnd;
        }

        asset.Warranty.Provider = Value(row, WarrantyProviderColumn) ?? asset.Warranty.Provider;

        return null;
    }

    private static string Value(ContentTransferImportRow row, string column)
        => row.Get(column) is { } value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    private static bool TryParseDate(string value, out DateOnly date)
        => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}

using System.ComponentModel.DataAnnotations;
using System.Globalization;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Core.Services;

/// <summary>
/// Checks, numbers and stamps software licenses.
/// </summary>
internal sealed class SoftwareLicenseHandler : CatalogEntryHandlerBase<SoftwareLicense>
{
    private const string Prefix = "SL-";

    private readonly ISession _session;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public SoftwareLicenseHandler(ISession session, IClock clock, IStringLocalizer<SoftwareLicenseHandler> stringLocalizer)
    {
        _session = session;
        _clock = clock;
        S = stringLocalizer;
    }

    public override Task InitializedAsync(InitializedContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override async Task CreatingAsync(CreatingContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(context.Model.Number))
        {
            var numbers = await _session.QueryIndex<SoftwareLicenseIndex>(index => index.Number.StartsWith(Prefix), collection: AssetsConstants.CollectionName).ListAsync(cancellationToken);
            var highest = numbers
                .Select(index => int.TryParse(index.Number.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0)
                .DefaultIfEmpty(0)
                .Max();

            context.Model.Number = string.Create(CultureInfo.InvariantCulture, $"{Prefix}{highest + 1:00000}");
        }
    }

    public override Task UpdatingAsync(UpdatingContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
    {
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override async Task ValidatingAsync(ValidatingContext<SoftwareLicense> context, CancellationToken cancellationToken = default)
    {
        var license = context.Model;

        license.Product = license.Product?.Trim();
        license.AssetIds = [.. (license.AssetIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct(StringComparer.Ordinal)];

        if (string.IsNullOrWhiteSpace(license.Product))
        {
            context.Result.Fail(new ValidationResult(S["The product is required."], [nameof(SoftwareLicense.Product)]));
        }

        if (license.Seats < 0)
        {
            context.Result.Fail(new ValidationResult(S["The seats can't be fewer than 0."], [nameof(SoftwareLicense.Seats)]));
        }
        else if (license.Seats > 0 && license.AssetIds.Count > license.Seats)
        {
            context.Result.Fail(new ValidationResult(S["The license has {0} seats but is installed on {1} assets.", license.Seats, license.AssetIds.Count], [nameof(SoftwareLicense.AssetIds)]));
        }

        if (license.AssetIds.Count > 0)
        {
            var ids = license.AssetIds.ToArray();
            var found = await _session.QueryIndex<AssetIndex>(index => index.ItemId.IsIn(ids), collection: AssetsConstants.CollectionName).CountAsync(cancellationToken);

            if (found != ids.Length)
            {
                context.Result.Fail(new ValidationResult(S["An asset the license is installed on doesn't exist."], [nameof(SoftwareLicense.AssetIds)]));
            }
        }
    }
}

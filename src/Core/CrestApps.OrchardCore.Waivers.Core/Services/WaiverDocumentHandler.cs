using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Waivers.Core.Indexes;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Waivers.Core.Services;

/// <summary>
/// Stamps, sanitizes and checks waiver documents, for the editor and recipes alike. A recipe's values are applied here.
/// </summary>
internal sealed class WaiverDocumentHandler : CatalogEntryHandlerBase<WaiverDocument>
{
    // The longest interval a signature may count for.
    internal const int MaxDays = 3650;
    internal const int MaxMonths = 120;

    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly IHtmlSanitizerService _sanitizer;

    internal readonly IStringLocalizer S;

    public WaiverDocumentHandler(
        ISession session,
        IClock clock,
        IHtmlSanitizerService sanitizer,
        IStringLocalizer<WaiverDocumentHandler> stringLocalizer)
    {
        _session = session;
        _clock = clock;
        _sanitizer = sanitizer;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task InitializingAsync(InitializingContext<WaiverDocument> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        Normalize(context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task InitializedAsync(InitializedContext<WaiverDocument> context, CancellationToken cancellationToken = default)
    {
        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }

        context.Model.ResignInterval ??= new WaiverResignInterval();
        context.Model.Versions ??= [];

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task UpdatingAsync(UpdatingContext<WaiverDocument> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        Normalize(context.Model);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task CreatingAsync(CreatingContext<WaiverDocument> context, CancellationToken cancellationToken = default)
    {
        Normalize(context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override async Task ValidatingAsync(ValidatingContext<WaiverDocument> context, CancellationToken cancellationToken = default)
    {
        var document = context.Model;
        var interval = document.ResignInterval ?? new WaiverResignInterval();

        if (string.IsNullOrWhiteSpace(document.Name))
        {
            context.Result.Fail(new ValidationResult(S["The name is required."], [nameof(WaiverDocument.Name)]));
        }
        else
        {
            var name = document.Name.Trim();
            var others = await _session.QueryIndex<WaiverDocumentIndex>(index => index.Name == name && index.ItemId != document.ItemId, collection: WaiversConstants.CollectionName)
                .CountAsync(cancellationToken);

            if (others > 0)
            {
                context.Result.Fail(new ValidationResult(S["Another document is already named '{0}'.", name], [nameof(WaiverDocument.Name)]));
            }
        }

        if ((document.SignatureMethods & (WaiverSignatureMethods.Typed | WaiverSignatureMethods.Drawn)) == WaiverSignatureMethods.None)
        {
            context.Result.Fail(new ValidationResult(S["Choose at least one way to sign."], [nameof(WaiverDocument.SignatureMethods)]));
        }

        switch (interval.Kind)
        {
            case WaiverResignIntervalKind.Never:
                break;
            case WaiverResignIntervalKind.Days when interval.Value is < 1 or > MaxDays:
                context.Result.Fail(new ValidationResult(S["A signature counts for 1 to {0} days.", MaxDays], [nameof(WaiverDocument.ResignInterval)]));
                break;
            case WaiverResignIntervalKind.Months when interval.Value is < 1 or > MaxMonths:
                context.Result.Fail(new ValidationResult(S["A signature counts for 1 to {0} months.", MaxMonths], [nameof(WaiverDocument.ResignInterval)]));
                break;
            case WaiverResignIntervalKind.Season when !WaiverStandings.IsValidSeasonStart(interval.SeasonStartMonth, interval.SeasonStartDay):
                context.Result.Fail(new ValidationResult(S["A season starts on a day that every year has, such as September 1."], [nameof(WaiverDocument.ResignInterval)]));
                break;
            case WaiverResignIntervalKind.Days or WaiverResignIntervalKind.Months or WaiverResignIntervalKind.Season:
                break;
            default:
                context.Result.Fail(new ValidationResult(S["Choose how often the document is signed again."], [nameof(WaiverDocument.ResignInterval)]));
                break;
        }

        if (document.Versions is not { Count: > 0 } versions)
        {
            context.Result.Fail(new ValidationResult(S["Enter the text people sign."], [nameof(WaiverDocument.Versions)]));
        }
        else if (versions.Any(version => version.Number < 1 || string.IsNullOrWhiteSpace(version.Body))
            || versions.Zip(versions.Skip(1)).Any(pair => pair.Second.Number <= pair.First.Number))
        {
            context.Result.Fail(new ValidationResult(S["Each version has a text and a number higher than the one before."], [nameof(WaiverDocument.Versions)]));
        }
    }

    private void Normalize(WaiverDocument document)
    {
        document.Name = document.Name?.Trim();
        document.Description = string.IsNullOrWhiteSpace(document.Description) ? null : document.Description.Trim();
        document.ResignInterval ??= new WaiverResignInterval();
        document.Versions ??= [];

        foreach (var version in document.Versions)
        {
            if (!string.IsNullOrEmpty(version.Body))
            {
                version.Body = _sanitizer.Sanitize(version.Body).Trim();
            }
        }
    }
}

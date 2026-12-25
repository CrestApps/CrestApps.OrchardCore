using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// The named values the criteria of a coverage rule offer in the agreement editor: work roles and rate cards (Rates),
/// time stages (Time Tracker), Business Hours schedules, the kinds of records work is on and the account's locations.
/// A building block whose feature is off offers nothing, so the editor leaves its criterion out.
/// </summary>
internal sealed class AgreementCoverageChoices
{
    private readonly IServiceProvider _services;
    private readonly IStringLocalizerFactory _localizerFactory;

    public AgreementCoverageChoices(IServiceProvider services, IStringLocalizerFactory localizerFactory)
    {
        _services = services;
        _localizerFactory = localizerFactory;
    }

    public async Task<IReadOnlyList<CoverageFilterChoice>> WorkRolesAsync(CancellationToken cancellationToken = default)
        => _services.GetService<IWorkRoleManager>() is { } manager
            ? Sort((await manager.GetAllAsync(cancellationToken)).Select(role => new CoverageFilterChoice(role.ItemId, role.Name)))
            : [];

    public async Task<IReadOnlyList<CoverageFilterChoice>> RateCardsAsync(CancellationToken cancellationToken = default)
        => _services.GetService<IRateCardManager>() is { } manager
            ? Sort((await manager.GetAllAsync(cancellationToken)).Select(card => new CoverageFilterChoice(card.ItemId, card.Name)))
            : [];

    public async Task<IReadOnlyList<CoverageFilterChoice>> StagesAsync(CancellationToken cancellationToken = default)
        => _services.GetService<ITimeStageManager>() is { } manager
            ? [.. (await manager.GetAllAsync(cancellationToken)).OrderBy(stage => stage.Position).Select(stage => new CoverageFilterChoice(stage.ItemId, stage.Name))]
            : [];

    public async Task<IReadOnlyList<CoverageFilterChoice>> SchedulesAsync(CancellationToken cancellationToken = default)
        => _services.GetService<IHoursScheduleSource>() is { } source
            ? Sort((await source.ListAsync(cancellationToken)).Select(schedule => new CoverageFilterChoice(schedule.Id, schedule.Name)))
            : [];

    public IReadOnlyList<CoverageFilterChoice> RecordKinds()
        => _services.GetService<IRecordDirectory>() is { } directory
            ? Sort(directory.Sources.Select(source => new CoverageFilterChoice(source.Kind, _localizerFactory.Localize(source.DisplayName).Value)))
            : [];

    public async Task<IReadOnlyList<CoverageFilterChoice>> SitesAsync(string accountId)
    {
        if (string.IsNullOrEmpty(accountId) || _services.GetService<IContentManager>() is not { } contentManager)
        {
            return [];
        }

        var account = await contentManager.GetAsync(accountId, VersionOptions.Latest);

        if (account is null || !account.TryGet<AccountLocationsPart>(out var part))
        {
            return [];
        }

        return Sort((part.Locations ?? [])
            .Where(location => !string.IsNullOrEmpty(location?.LocationId))
            .Select(location => new CoverageFilterChoice(location.LocationId, string.IsNullOrWhiteSpace(location.Name) ? location.LocationId : location.Name)));
    }

    private static List<CoverageFilterChoice> Sort(IEnumerable<CoverageFilterChoice> choices)
        => [.. choices
            .Where(choice => !string.IsNullOrEmpty(choice.Value))
            .DistinctBy(choice => choice.Value, StringComparer.Ordinal)
            .Select(choice => string.IsNullOrWhiteSpace(choice.Text) ? choice with { Text = choice.Value } : choice)
            .OrderBy(choice => choice.Text, StringComparer.CurrentCultureIgnoreCase)];
}

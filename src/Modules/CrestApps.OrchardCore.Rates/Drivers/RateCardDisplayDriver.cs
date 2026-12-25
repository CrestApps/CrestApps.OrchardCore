using System.Globalization;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Rates.ViewModels;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Rates.Drivers;

/// <summary>
/// The rate card's list row, its general card (name, scope, currency, dates, default rate) and its rates card: a grid
/// of work roles by Time Tracker stages, one rate or multiplier per cell.
/// </summary>
internal sealed class RateCardDisplayDriver : DisplayDriver<RateCard>
{
    private static readonly LocalizationSource _rateCardSource = LocalizationSource.Create<RateCardDisplayDriver>("Rate card");
    private static readonly LocalizationSource _ratesSource = LocalizationSource.Create<RateCardDisplayDriver>("Rates");

    private const int ScopeChoices = 200;
    private const string DefaultChoice = RatesConstants.ScopeKinds.Default;

    private readonly WorkRoleStore _workRoles;
    private readonly ITimeStageManager _stages;
    private readonly IEnumerable<IRateScopeProvider> _scopeProviders;
    private readonly RateScopeOptions _scopeOptions;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly IProductCurrencyProvider _currencies;

    internal readonly IStringLocalizer S;

    public RateCardDisplayDriver(
        WorkRoleStore workRoles,
        ITimeStageManager stages,
        IEnumerable<IRateScopeProvider> scopeProviders,
        IOptions<RateScopeOptions> scopeOptions,
        IStringLocalizerFactory localizerFactory,
        IEnumerable<IProductCurrencyProvider> currencies,
        IStringLocalizer<RateCardDisplayDriver> stringLocalizer)
    {
        _workRoles = workRoles;
        _stages = stages;
        _scopeProviders = scopeProviders;
        _scopeOptions = scopeOptions.Value;
        _localizerFactory = localizerFactory;

        // The managed currencies come from Products, when it is on.
        _currencies = currencies.LastOrDefault();
        S = stringLocalizer;
    }

    public override async Task<IDisplayResult> DisplayAsync(RateCard card, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        var scope = await DescribeScopeAsync(card.ScopeKind, card.Scope);

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = $"{card.Name} {card.Currency} {scope} {card.Status}".ToLowerInvariant();
        }

        return Combine(
            View("RateCard_Fields_SummaryAdmin", card)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            Initialize<RateCardSummaryViewModel>("RateCard_Tags_SummaryAdmin", model =>
            {
                model.Card = card;
                model.Scope = scope;
            })
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Tags:5")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Details:5"),
            View("RateCard_Buttons_SummaryAdmin", card).Location("Actions:5"),
            View("RateCard_ActionsMenu_SummaryAdmin", card).Location("ActionsMenu:10"));
    }

    public override async Task<IDisplayResult> EditAsync(RateCard card, BuildEditorContext context)
    {
        var choices = await BuildScopeChoicesAsync(card);
        var roles = await _workRoles.ListAsync(activeOnly: false);
        var stages = await _stages.GetAllAsync();
        var usedRoles = card.Lines.Select(line => line.WorkRoleId).Where(id => id is not null).ToHashSet(StringComparer.Ordinal);
        var usedStages = card.Lines.Select(line => line.TimeStageId).Where(id => id is not null).ToHashSet(StringComparer.Ordinal);
        var currencies = await _currencies.GetSelectListAsync(card.Currency);

        return Combine(
            Initialize<RateCardViewModel>("RateCardFields_Edit", model =>
            {
                model.Name = card.Name;
                model.Description = card.Description;
                model.Currency = card.Currency;
                model.Currencies = currencies;
                model.AppliesTo = ToChoice(card.ScopeKind, card.Scope);
                model.EffectiveFrom = card.EffectiveFrom == default ? null : card.EffectiveFrom;
                model.EffectiveTo = card.EffectiveTo;
                model.DefaultRate = card.DefaultRate?.ToString(CultureInfo.CurrentCulture);
                model.Status = card.Status;
                model.AppliesToOptions = choices;
            }).Location(l => l.Zone("Content", "1").Card(_rateCardSource, "10")),
            Initialize<RateCardGridViewModel>("RateCardGrid_Edit", model =>
            {
                model.Currency = card.Currency;
                model.Roles = roles
                    .Where(role => role.Active || usedRoles.Contains(role.ItemId))
                    .Select(role => new RateGridAxis(role.ItemId, role.Name, !role.Active))
                    .ToList();
                model.Stages = stages
                    .Where(stage => stage.Enabled || usedStages.Contains(stage.ItemId))
                    .OrderBy(stage => stage.Position)
                    .ThenBy(stage => stage.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(stage => new RateGridAxis(stage.ItemId, stage.Name, !stage.Enabled))
                    .ToList();
                model.Cells = card.Lines.Select(line => new RateGridCell
                {
                    RoleId = line.WorkRoleId,
                    StageId = line.TimeStageId,
                    Kind = line.Kind,
                    Value = line.Value.ToString(CultureInfo.CurrentCulture),
                }).ToList();
            }).Location(l => l.Zone("Content", "2").Card(_ratesSource, "20")));
    }

    public override async Task<IDisplayResult> UpdateAsync(RateCard card, UpdateEditorContext context)
    {
        var model = new RateCardViewModel();
        var grid = new RateCardGridViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);
        await context.Updater.TryUpdateModelAsync(grid, Prefix);

        card.Name = model.Name;
        card.Description = model.Description;
        card.Currency = model.Currency;

        if (TryParseChoice(model.AppliesTo, out var kind, out var scope))
        {
            card.ScopeKind = kind;
            card.Scope = scope;
        }
        else
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.AppliesTo), S["Choose what the card applies to."]);
        }

        card.EffectiveFrom = model.EffectiveFrom ?? card.EffectiveFrom;
        card.EffectiveTo = model.EffectiveTo;

        if (string.IsNullOrWhiteSpace(model.DefaultRate))
        {
            card.DefaultRate = null;
        }
        else if (Parse(model.DefaultRate) is { } defaultRate)
        {
            card.DefaultRate = defaultRate;
        }
        else
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DefaultRate), S["Enter the default rate as a number, such as 120.00."]);
        }

        var lines = new List<RateLine>();

        foreach (var cell in grid.Cells ?? [])
        {
            if (string.IsNullOrWhiteSpace(cell.Value))
            {
                continue;
            }

            if (Parse(cell.Value) is not { } value)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(grid.Cells), S["Enter each rate as a number, such as 150.00, and each multiplier as a factor, such as 1.5."]);

                continue;
            }

            lines.Add(new RateLine
            {
                WorkRoleId = string.IsNullOrEmpty(cell.RoleId) ? null : cell.RoleId,
                TimeStageId = string.IsNullOrEmpty(cell.StageId) ? null : cell.StageId,
                Kind = cell.Kind,
                Value = value,
            });
        }

        card.Lines = lines;

        return await EditAsync(card, context);
    }

    private async Task<IList<SelectListItem>> BuildScopeChoicesAsync(RateCard card)
    {
        var items = new List<SelectListItem>
        {
            new(S["Everyone (the default card)"], DefaultChoice),
        };

        foreach (var (kind, name) in _scopeOptions.Scopes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (_scopeProviders.FirstOrDefault(provider => string.Equals(provider.ScopeKind, kind, StringComparison.OrdinalIgnoreCase)) is not { } provider)
            {
                continue;
            }

            var group = new SelectListGroup { Name = Localize(name) };
            var records = (await provider.SearchAsync(null, ScopeChoices)).ToList();

            if (string.Equals(card.ScopeKind, kind, StringComparison.OrdinalIgnoreCase)
                && !card.Scope.IsEmpty
                && !records.Any(record => record.Scope == card.Scope))
            {
                records.Insert(0, new RateScopeChoice(card.Scope, await provider.GetDisplayTextAsync(card.Scope) ?? card.Scope.Id));
            }

            items.AddRange(records.Select(record => new SelectListItem(record.DisplayText, ToChoice(kind, record.Scope)) { Group = group }));
        }

        return items;
    }

    private async Task<string> DescribeScopeAsync(string kind, RecordRef scope)
    {
        if (string.IsNullOrEmpty(kind) || string.Equals(kind, RatesConstants.ScopeKinds.Default, StringComparison.OrdinalIgnoreCase))
        {
            return S["Everyone"];
        }

        var provider = _scopeProviders.FirstOrDefault(provider => string.Equals(provider.ScopeKind, kind, StringComparison.OrdinalIgnoreCase));
        var name = provider is null ? null : await provider.GetDisplayTextAsync(scope);
        var kindName = _scopeOptions.Scopes.TryGetValue(kind, out var source) ? Localize(source) : kind;

        return $"{kindName}: {name ?? scope.Id}";
    }

    private string Localize(LocalizationSource source)
        => _localizerFactory.Localize(source).Value;

    internal static string ToChoice(string kind, RecordRef scope)
        => string.IsNullOrEmpty(kind) || string.Equals(kind, RatesConstants.ScopeKinds.Default, StringComparison.OrdinalIgnoreCase) || scope.IsEmpty
            ? DefaultChoice
            : $"{kind}|{scope.Kind}:{scope.Id}";

    internal static bool TryParseChoice(string value, out string kind, out RecordRef scope)
    {
        kind = RatesConstants.ScopeKinds.Default;
        scope = default;

        if (string.IsNullOrWhiteSpace(value) || string.Equals(value, DefaultChoice, StringComparison.Ordinal))
        {
            return true;
        }

        var bar = value.IndexOf('|', StringComparison.Ordinal);
        var colon = value.IndexOf(':', bar + 1);

        if (bar <= 0 || colon <= bar + 1 || colon == value.Length - 1)
        {
            return false;
        }

        kind = value[..bar];
        scope = new RecordRef(value[(bar + 1)..colon], value[(colon + 1)..]);

        return true;
    }

    private static decimal? Parse(string value)
        => decimal.TryParse(value, NumberStyles.Number, CultureInfo.CurrentCulture, out var parsed)
            || decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out parsed)
            ? parsed
            : null;
}

using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// The Coverage card of the agreement editor: the rules of the work the agreement covers or leaves out, and whether it
/// is the account's default agreement.
/// </summary>
internal sealed class AgreementCoverageDisplayDriver : DisplayDriver<Agreement>
{
    private static readonly LocalizationSource _coverageSource = LocalizationSource.Create<AgreementCoverageDisplayDriver>("Coverage");

    private readonly IEnumerable<ICoverageSubjectFilter> _filters;
    private readonly AgreementCoverageFilterNames _names;
    private readonly AgreementCoverageChoices _choices;
    private readonly IAgreementShapeState _shapeState;

    internal readonly IStringLocalizer S;

    public AgreementCoverageDisplayDriver(
        IEnumerable<ICoverageSubjectFilter> filters,
        AgreementCoverageFilterNames names,
        AgreementCoverageChoices choices,
        IAgreementShapeState shapeState,
        IStringLocalizer<AgreementCoverageDisplayDriver> stringLocalizer)
    {
        _shapeState = shapeState;
        _filters = filters;
        _names = names;
        _choices = choices;
        S = stringLocalizer;
    }

    /// <summary>
    /// The name the card's fields are posted under. Each card of the editor has its own, as each has a list named
    /// <c>Rows</c>.
    /// </summary>
    internal const string FieldPrefix = "AgreementCoverage";

    public override IDisplayResult Edit(Agreement agreement, BuildEditorContext context)
        => BuildEditor(agreement, []);

    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        var model = new AgreementCoverageViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var rows = model.Rows ?? [];
        var keys = AgreementRepeaterRows.KeysOfKept(rows, await AgreementRepeaterRows.ReadPostedKeysAsync(context.Updater, $"{Prefix}.{nameof(model.Rows)}"), Keeps);

        agreement.IsAccountDefault = model.IsAccountDefault;
        var stored = agreement.CoverageRules ?? [];
        agreement.CoverageRules = [.. rows.Where(Keeps).Select(row => KeepUnregistered(ToRule(row), row is { IsNew: false, Position: { } position } && position >= 0 && position < stored.Count ? stored[position] : null, IsRegistered))];

        return BuildEditor(agreement, keys);
    }

    /// <inheritdoc/>
    protected override void BuildPrefix(Agreement model, string htmlFieldPrefix)
        => Prefix = string.IsNullOrEmpty(htmlFieldPrefix) ? FieldPrefix : $"{htmlFieldPrefix}.{FieldPrefix}";

    // A removed row, or a new one with nothing chosen, is dropped.
    private static bool Keeps(CoverageRuleRowViewModel row)
        => !row.Remove && !(row.IsNew && IsEmpty(row));

    private bool IsRegistered(string kind)
        => string.Equals(kind, CoverageSubjectKinds.RecordKind, StringComparison.OrdinalIgnoreCase)
            || _filters.Any(filter => string.Equals(filter.Kind, kind, StringComparison.OrdinalIgnoreCase));

    private ShapeResult BuildEditor(Agreement agreement, IReadOnlyList<string> postedKeys)
        => Initialize<AgreementCoverageViewModel>("AgreementCoverage_Edit", async model =>
        {
            model.IsAccountDefault = agreement.IsAccountDefault;
            model.Rows = [.. (agreement.CoverageRules ?? []).Select((rule, position) =>
            {
                var row = ToRow(rule);
                row.Position = position;
                row.KeptFilters = [.. (rule.SubjectFilters ?? []).Where(filter => !IsRegistered(filter.Kind)).Select(filter => _names.NameOf(filter.Kind)).Distinct(StringComparer.Ordinal)];

                return row;
            })];
            model.RowKeys = postedKeys;
            model.HasEarlierTerms = agreement.CoverageRules is not { Count: > 0 } && agreement.Properties?.Count > 0 && !await _shapeState.CoverageVerifiedAsync();

            var options = new List<CoverageFilterOption>
            {
                new(CoverageSubjectKinds.RecordKind, S["Record kinds"], _choices.RecordKinds()),
            };

            foreach (var filter in _filters)
            {
                options.Add(new CoverageFilterOption(filter.Kind, _names.NameOf(filter.Kind), await filter.ListChoicesAsync()));
            }

            model.Filters = options;
            model.WorkRoleChoices = await _choices.WorkRolesAsync();
            model.StageChoices = await _choices.StagesAsync();
            model.SiteChoices = await _choices.SitesAsync(agreement.AccountId);
            model.ScheduleChoices = await _choices.SchedulesAsync();
            model.RateCardChoices = await _choices.RateCardsAsync();
        }).Location(l => l.Zone("Content", "3").Card(_coverageSource, "30"));

    internal static CoverageRuleRowViewModel ToRow(CoverageRule rule)
        => new()
        {
            Include = rule.Include,
            WorkRoles = [.. rule.WorkRoleIds ?? []],
            Stages = [.. rule.TimeStageIds ?? []],
            Sites = [.. rule.SiteIds ?? []],
            Subjects = [.. (rule.SubjectFilters ?? []).Where(filter => !string.IsNullOrEmpty(filter.Kind)).GroupBy(filter => filter.Kind, StringComparer.OrdinalIgnoreCase)
                .Select(group => new CoverageSubjectRowViewModel { Kind = group.Key, Values = [.. group.SelectMany(filter => filter.Values ?? []).Distinct(StringComparer.Ordinal)] })],
            ScheduleId = rule.TimeWindow?.HoursScheduleId,
            Inside = rule.TimeWindow?.Inside ?? true,
            RateCardId = rule.RateCardId,
        };

    internal static CoverageRule ToRule(CoverageRuleRowViewModel row)
        => new()
        {
            Include = row.Include,
            WorkRoleIds = Split(row.WorkRoles),
            TimeStageIds = Split(row.Stages),
            SiteIds = Split(row.Sites),
            SubjectFilters = [.. (row.Subjects ?? [])
                .Where(subject => !string.IsNullOrWhiteSpace(subject?.Kind))
                .GroupBy(subject => subject.Kind.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(group => new CoverageSubjectFilter { Kind = group.Key, Values = Split(group.SelectMany(subject => subject.Values ?? [])) })
                .Where(filter => filter.Values.Count > 0)],
            TimeWindow = string.IsNullOrWhiteSpace(row.ScheduleId) ? null : new CoverageTimeWindow { HoursScheduleId = row.ScheduleId.Trim(), Inside = row.Inside },
            RateCardId = string.IsNullOrWhiteSpace(row.RateCardId) ? null : row.RateCardId.Trim(),
        };

    /// <summary>
    /// Keeps the filters of a stored rule that the page doesn't show, because the feature that registers them is off:
    /// without them the rule would match more work.
    /// </summary>
    /// <param name="rule">The rule as it was posted.</param>
    /// <param name="stored">The rule it edits, if any.</param>
    /// <param name="isRegistered">Tells whether the page shows filters of a kind.</param>
    /// <returns>The rule.</returns>
    internal static CoverageRule KeepUnregistered(CoverageRule rule, CoverageRule stored, Func<string, bool> isRegistered)
    {
        var kept = (stored?.SubjectFilters ?? []).Where(filter => !string.IsNullOrEmpty(filter.Kind) && !isRegistered(filter.Kind)).ToList();

        if (kept.Count > 0)
        {
            // In the order they were, so a save that changes nothing leaves no amendment.
            var order = stored.SubjectFilters.Select(filter => filter.Kind).ToList();
            rule.SubjectFilters = [.. rule.SubjectFilters
                .Where(filter => isRegistered(filter.Kind))
                .Concat(kept)
                .OrderBy(filter => order.FindIndex(kind => string.Equals(kind, filter.Kind, StringComparison.OrdinalIgnoreCase)) is >= 0 and var place ? place : int.MaxValue)];
        }

        return rule;
    }

    internal static bool IsEmpty(CoverageRuleRowViewModel row)
        => Split(row.WorkRoles).Count == 0
            && Split(row.Stages).Count == 0
            && Split(row.Sites).Count == 0
            && string.IsNullOrWhiteSpace(row.ScheduleId)
            && string.IsNullOrWhiteSpace(row.RateCardId)
            && (row.Subjects ?? []).All(subject => Split(subject?.Values).Count == 0)
            && !row.AddCatchAll;

    // A multi-select posts one value each; a text box for a filter without a list of values posts them comma-separated.
    private static List<string> Split(IEnumerable<string> values)
        => [.. (values ?? [])
            .SelectMany(value => (value ?? string.Empty).Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.Ordinal)];
}

/// <summary>
/// The names people see for the coverage subject filter kinds.
/// </summary>
internal sealed class AgreementCoverageFilterNames
{
    private readonly IStringLocalizer S;

    public AgreementCoverageFilterNames(IStringLocalizer<AgreementCoverageFilterNames> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public string NameOf(string kind)
        => kind switch
        {
            "Desk" => S["Desks"],
            "TicketType" => S["Ticket types"],
            "Category" => S["Categories"],
            CoverageSubjectKinds.RecordKind => S["Record kinds"],
            _ => kind,
        };
}

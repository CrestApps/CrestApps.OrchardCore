using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Agreements.Drivers;

/// <summary>
/// The Coverage card of the agreement editor: the rules of the work the agreement covers or leaves out, and whether it
/// is the account's default agreement.
/// </summary>
internal sealed class AgreementCoverageDisplayDriver : DisplayDriver<Agreement>
{
    private readonly IEnumerable<ICoverageSubjectFilter> _filters;
    private readonly AgreementCoverageFilterNames _names;

    internal readonly IStringLocalizer S;

    public AgreementCoverageDisplayDriver(IEnumerable<ICoverageSubjectFilter> filters, AgreementCoverageFilterNames names, IStringLocalizer<AgreementCoverageDisplayDriver> stringLocalizer)
    {
        _filters = filters;
        _names = names;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(Agreement agreement, BuildEditorContext context)
        => Initialize<AgreementCoverageViewModel>("AgreementCoverage_Edit", async model =>
        {
            model.IsAccountDefault = agreement.IsAccountDefault;
            model.Rows = [.. (agreement.CoverageRules ?? []).Select(ToRow), new CoverageRuleRowViewModel { IsNew = true }];
            model.HasEarlierTerms = agreement.CoverageRules is not { Count: > 0 } && agreement.Properties?.Count > 0;

            var options = new List<CoverageFilterOption>
            {
                new(CoverageSubjectKinds.RecordKind, S["Record kinds"], []),
            };

            foreach (var filter in _filters)
            {
                options.Add(new CoverageFilterOption(filter.Kind, _names.NameOf(filter.Kind), await filter.ListChoicesAsync()));
            }

            model.Filters = options;
        }).Location(l => l.Zone("Content", "3").Card(S["Coverage"], "30"));

    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        var model = new AgreementCoverageViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        agreement.IsAccountDefault = model.IsAccountDefault;
        agreement.CoverageRules = [.. (model.Rows ?? []).Where(row => !row.Remove && !(row.IsNew && IsEmpty(row))).Select(ToRule)];

        return Edit(agreement, context);
    }

    private static CoverageRuleRowViewModel ToRow(CoverageRule rule)
        => new()
        {
            Include = rule.Include,
            WorkRoles = string.Join(", ", rule.WorkRoleIds ?? []),
            Stages = string.Join(", ", rule.TimeStageIds ?? []),
            Sites = string.Join(", ", rule.SiteIds ?? []),
            Subjects = (rule.SubjectFilters ?? []).Where(filter => !string.IsNullOrEmpty(filter.Kind)).GroupBy(filter => filter.Kind, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => string.Join(", ", group.SelectMany(filter => filter.Values ?? [])), StringComparer.OrdinalIgnoreCase),
            ScheduleId = rule.TimeWindow?.HoursScheduleId,
            Inside = rule.TimeWindow?.Inside ?? true,
            RateCardId = rule.RateCardId,
        };

    private static CoverageRule ToRule(CoverageRuleRowViewModel row)
        => new()
        {
            Include = row.Include,
            WorkRoleIds = Split(row.WorkRoles),
            TimeStageIds = Split(row.Stages),
            SiteIds = Split(row.Sites),
            SubjectFilters = [.. (row.Subjects ?? []).Select(pair => new CoverageSubjectFilter { Kind = pair.Key, Values = Split(pair.Value) }).Where(filter => filter.Values.Count > 0)],
            TimeWindow = string.IsNullOrWhiteSpace(row.ScheduleId) ? null : new CoverageTimeWindow { HoursScheduleId = row.ScheduleId.Trim(), Inside = row.Inside },
            RateCardId = string.IsNullOrWhiteSpace(row.RateCardId) ? null : row.RateCardId.Trim(),
        };

    private static bool IsEmpty(CoverageRuleRowViewModel row)
        => string.IsNullOrWhiteSpace(row.WorkRoles)
            && string.IsNullOrWhiteSpace(row.Stages)
            && string.IsNullOrWhiteSpace(row.Sites)
            && string.IsNullOrWhiteSpace(row.ScheduleId)
            && string.IsNullOrWhiteSpace(row.RateCardId)
            && (row.Subjects ?? []).Values.All(string.IsNullOrWhiteSpace)
            && !row.AddCatchAll;

    private static List<string> Split(string value)
        => [.. (value ?? string.Empty).Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal)];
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

using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Agreements.ViewModels;

public class AgreementCoverageViewModel
{
    public bool IsAccountDefault { get; set; }

    public List<CoverageRuleRowViewModel> Rows { get; set; } = [];

    /// <summary>
    /// Gets or sets the keys the rows were posted under, when the page comes back after a refused save, so each row is
    /// drawn under its own key (<see cref="AgreementRepeaterRows.KeyOf"/>).
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> RowKeys { get; set; } = [];

    [BindNever]
    public bool HasEarlierTerms { get; set; }

    [BindNever]
    public IReadOnlyList<CoverageFilterOption> Filters { get; set; } = [];

    [BindNever]
    public IReadOnlyList<CoverageFilterChoice> WorkRoleChoices { get; set; } = [];

    [BindNever]
    public IReadOnlyList<CoverageFilterChoice> StageChoices { get; set; } = [];

    [BindNever]
    public IReadOnlyList<CoverageFilterChoice> SiteChoices { get; set; } = [];

    [BindNever]
    public IReadOnlyList<CoverageFilterChoice> ScheduleChoices { get; set; } = [];

    [BindNever]
    public IReadOnlyList<CoverageFilterChoice> RateCardChoices { get; set; } = [];
}

public class CoverageRuleRowViewModel
{
    public bool Include { get; set; } = true;

    public string[] WorkRoles { get; set; } = [];

    public string[] Stages { get; set; } = [];

    public string[] Sites { get; set; } = [];

    public List<CoverageSubjectRowViewModel> Subjects { get; set; } = [];

    public string ScheduleId { get; set; }

    public bool Inside { get; set; } = true;

    public string RateCardId { get; set; }

    public bool Remove { get; set; }

    public bool IsNew { get; set; }

    /// <summary>
    /// Gets or sets the place of the stored rule the row edits, so what the page can't show of it is kept.
    /// </summary>
    public int? Position { get; set; }

    /// <summary>
    /// Gets or sets the names of the rule's filters whose feature is off: they still limit it, and are kept.
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> KeptFilters { get; set; } = [];

    public bool AddCatchAll { get; set; }

    public string[] ValuesOf(string kind)
        => Subjects?.FirstOrDefault(subject => string.Equals(subject.Kind, kind, StringComparison.OrdinalIgnoreCase))?.Values ?? [];
}

public class CoverageSubjectRowViewModel
{
    public string Kind { get; set; }

    public string[] Values { get; set; } = [];
}

public sealed record CoverageFilterOption(string Kind, string DisplayName, IReadOnlyList<CoverageFilterChoice> Choices);

using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Agreements.ViewModels;

/// <summary>
/// The Coverage card of the agreement editor.
/// </summary>
public class AgreementCoverageViewModel
{
    /// <summary>
    /// Gets or sets whether the agreement is the account's default agreement: it wins ties of specificity and start.
    /// </summary>
    public bool IsAccountDefault { get; set; }

    /// <summary>
    /// Gets or sets the rules, and an empty row to add one.
    /// </summary>
    public List<CoverageRuleRowViewModel> Rows { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the agreement keeps terms of another module that cover work until rules are added.
    /// </summary>
    [BindNever]
    public bool HasEarlierTerms { get; set; }

    /// <summary>
    /// Gets or sets the subject filters rules can name.
    /// </summary>
    [BindNever]
    public IReadOnlyList<CoverageFilterOption> Filters { get; set; } = [];
}

/// <summary>
/// A coverage rule in the editor; lists are separated by commas.
/// </summary>
public class CoverageRuleRowViewModel
{
    /// <summary>
    /// Gets or sets whether the rule covers (rather than leaves out) the work it matches.
    /// </summary>
    public bool Include { get; set; } = true;

    /// <summary>
    /// Gets or sets the work role ids.
    /// </summary>
    public string WorkRoles { get; set; }

    /// <summary>
    /// Gets or sets the Time Tracker stage ids.
    /// </summary>
    public string Stages { get; set; }

    /// <summary>
    /// Gets or sets the site ids.
    /// </summary>
    public string Sites { get; set; }

    /// <summary>
    /// Gets or sets the subject filter values, by filter kind.
    /// </summary>
    public Dictionary<string, string> Subjects { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the Business Hours schedule of the time window, if any.
    /// </summary>
    public string ScheduleId { get; set; }

    /// <summary>
    /// Gets or sets whether the time window is inside the open hours.
    /// </summary>
    public bool Inside { get; set; } = true;

    /// <summary>
    /// Gets or sets the rate card covered work is priced with.
    /// </summary>
    public string RateCardId { get; set; }

    /// <summary>
    /// Gets or sets whether to remove the rule.
    /// </summary>
    public bool Remove { get; set; }

    /// <summary>
    /// Gets or sets whether the row adds a rule.
    /// </summary>
    public bool IsNew { get; set; }

    /// <summary>
    /// Gets or sets whether the new row adds a rule matching all work even with nothing filled in.
    /// </summary>
    public bool AddCatchAll { get; set; }
}

/// <summary>
/// A subject filter a coverage rule can name, with the values to pick from.
/// </summary>
/// <param name="Kind">The filter kind.</param>
/// <param name="DisplayName">The name people see.</param>
/// <param name="Choices">The values to pick from, if known.</param>
public sealed record CoverageFilterOption(string Kind, string DisplayName, IReadOnlyList<CoverageFilterChoice> Choices);
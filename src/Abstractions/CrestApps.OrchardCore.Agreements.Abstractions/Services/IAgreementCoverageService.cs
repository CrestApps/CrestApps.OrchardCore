using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Finds the agreement that covers a piece of work (plan M09 D rules 2 and 3): among the account's agreements in force
/// on the work date with an include rule matching the work, non-umbrella agreements first, then the most specific, the
/// earliest start, the account's default and the lowest number; an agreement whose exclude rule matches is passed over.
/// </summary>
public interface IAgreementCoverageService
{
    /// <summary>
    /// Finds the agreement that covers the work.
    /// </summary>
    /// <param name="request">The work.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The decision; its <see cref="CoverageDecision.Error"/> is set when the request lacks an account or a
    /// work date.</returns>
    Task<CoverageDecision> ResolveAsync(CoverageRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives the coverage rules an agreement is read with: its own, or until the migration of the terms other modules
    /// keep is verified, the rules those terms make.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The rules.</returns>
    Task<IReadOnlyList<CoverageRule>> GetRulesAsync(Agreement agreement, CancellationToken cancellationToken = default);
}

/// <summary>
/// A kind of filter on the subject of work that coverage rules can name, such as a ticket's desk. Consumers register
/// theirs with <c>AddCoverageSubjectFilter</c>; a subject of another kind has no value, so a rule naming values of the
/// filter never matches it.
/// </summary>
public interface ICoverageSubjectFilter
{
    /// <summary>
    /// Gets the filter's kind, such as <c>Desk</c>.
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// Gets whether values compare without case (ticket types do); otherwise they compare ordinally.
    /// </summary>
    bool IgnoreCase { get; }

    /// <summary>
    /// Gets the subject's value for the filter.
    /// </summary>
    /// <param name="subject">The subject.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The value, or <see langword="null"/> when the subject has none (such as a project for a desk filter).</returns>
    Task<string> GetValueAsync(RecordRef subject, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the values people can pick in a coverage rule.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The values with their names.</returns>
    Task<IReadOnlyList<CoverageFilterChoice>> ListChoicesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// A value people can pick for a coverage subject filter.
/// </summary>
/// <param name="Value">The value kept in the rule.</param>
/// <param name="Text">The name people see.</param>
public sealed record CoverageFilterChoice(string Value, string Text);

/// <summary>
/// Gives the coverage rules an agreement's earlier terms make, for an agreement whose rules were not written yet (the
/// dual-read of decision D-19). Tickets gives the rules of its ticket terms.
/// </summary>
public interface IAgreementCoverageFallback
{
    /// <summary>
    /// Gives the rules an agreement's terms make.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <returns>The rules, or nothing when the agreement keeps no terms of the module.</returns>
    IReadOnlyList<CoverageRule> GetRules(Agreement agreement);
}

/// <summary>
/// Tells whether work starts inside the open hours of a schedule, for coverage time windows.
/// </summary>
public interface IAgreementTimeWindow
{
    /// <summary>
    /// Tells whether a moment is inside the open hours of a schedule, in the schedule's time zone.
    /// </summary>
    /// <param name="scheduleId">The Business Hours schedule.</param>
    /// <param name="utc">The moment, in UTC.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it is inside, or <see langword="null"/> when the schedule is unknown.</returns>
    Task<bool?> IsInsideAsync(string scheduleId, DateTime utc, CancellationToken cancellationToken = default);
}

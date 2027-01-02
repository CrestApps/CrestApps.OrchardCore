using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// What a child tenant may use: the plan it is on, the features the plan includes and its limits. The registry of the
/// parent keeps it, and the broker writes it to the shell settings of the child tenant, where only the host can change it.
/// </summary>
public sealed partial class ChildTenantPlan
{
    /// <summary>
    /// Gets or sets the identifier of the plan in the module that sold it, or <see langword="null"/>.
    /// </summary>
    public string PlanId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the version of the plan, or <see langword="null"/>.
    /// </summary>
    public string PlanVersionId { get; set; }

    /// <summary>
    /// Gets or sets the name of the plan, as people see it.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the Orchard Core feature profile the child tenant uses, or <see langword="null"/> when every feature that
    /// isn't blocked is allowed. The parent policy names the profiles a parent may use.
    /// </summary>
    public string FeatureProfile { get; set; }

    /// <summary>
    /// Gets or sets the limits, by kind. A kind that is not listed has no limit.
    /// </summary>
    public Dictionary<string, long> Limits { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the limits that are higher for some time.
    /// </summary>
    public List<ChildTenantLimitException> Exceptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the name of the module that keeps the plan up to date, or <see langword="null"/> when a person set it. A
    /// person does not change a plan that a module keeps up to date.
    /// </summary>
    public string ManagedBy { get; set; }

    /// <summary>
    /// Gets a value indicating whether the plan says nothing.
    /// </summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(PlanId) &&
        string.IsNullOrWhiteSpace(PlanVersionId) &&
        string.IsNullOrWhiteSpace(Name) &&
        string.IsNullOrWhiteSpace(FeatureProfile) &&
        string.IsNullOrWhiteSpace(ManagedBy) &&
        (Limits is null || Limits.Count == 0) &&
        (Exceptions is null || Exceptions.Count == 0);

    /// <summary>
    /// Returns whether a text can be the kind of a limit. It is part of a settings key, so it holds no colon.
    /// </summary>
    /// <param name="kind">The kind.</param>
    public static bool IsLimitKind(string kind)
        => !string.IsNullOrEmpty(kind) && LimitKindRegex().IsMatch(kind);

    /// <summary>
    /// Returns a copy that can be changed without changing this plan.
    /// </summary>
    public ChildTenantPlan Clone()
        => new()
        {
            PlanId = PlanId,
            PlanVersionId = PlanVersionId,
            Name = Name,
            FeatureProfile = FeatureProfile,
            Limits = new Dictionary<string, long>(Limits ?? [], StringComparer.OrdinalIgnoreCase),
            Exceptions = [.. (Exceptions ?? []).Select(exception => new ChildTenantLimitException
            {
                Kind = exception.Kind,
                Limit = exception.Limit,
                EndsOn = exception.EndsOn,
                Reason = exception.Reason,
                GrantedBy = exception.GrantedBy,
            })],
            ManagedBy = ManagedBy,
        };

    /// <summary>
    /// Returns whether two plans say the same. No plan is the same as an empty one.
    /// </summary>
    /// <param name="first">The first plan, or <see langword="null"/>.</param>
    /// <param name="second">The second plan, or <see langword="null"/>.</param>
    public static bool AreSame(ChildTenantPlan first, ChildTenantPlan second)
    {
        first ??= new ChildTenantPlan();
        second ??= new ChildTenantPlan();

        return Same(first.PlanId, second.PlanId) &&
            Same(first.PlanVersionId, second.PlanVersionId) &&
            Same(first.Name, second.Name) &&
            Same(first.FeatureProfile, second.FeatureProfile) &&
            Same(first.ManagedBy, second.ManagedBy) &&
            Describe(first.Limits).SequenceEqual(Describe(second.Limits)) &&
            Describe(first.Exceptions).SequenceEqual(Describe(second.Exceptions));

        static bool Same(string left, string right)
            => string.Equals(left ?? string.Empty, right ?? string.Empty, StringComparison.Ordinal);
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9.-]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex LimitKindRegex();

    private static IEnumerable<(string Kind, long Limit)> Describe(Dictionary<string, long> limits)
        => (limits ?? []).Select(limit => (limit.Key.ToUpperInvariant(), limit.Value)).Order();

    private static IEnumerable<(string Kind, long Limit, DateOnly EndsOn, string Reason, string GrantedBy)> Describe(List<ChildTenantLimitException> exceptions)
        => (exceptions ?? []).Select(exception => (exception.Kind?.ToUpperInvariant(), exception.Limit, exception.EndsOn, exception.Reason, exception.GrantedBy)).Order();
}

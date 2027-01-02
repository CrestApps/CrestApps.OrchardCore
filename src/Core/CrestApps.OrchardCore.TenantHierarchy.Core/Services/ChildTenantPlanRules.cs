using System.Text.RegularExpressions;
using CrestApps.OrchardCore.TenantHierarchy.Models;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Services;

/// <summary>
/// The rules of a <see cref="ChildTenantPlan"/> that don't depend on the site: what can be written to shell settings and read
/// back the same.
/// </summary>
public static partial class ChildTenantPlanRules
{
    /// <summary>
    /// The longest name or identifier.
    /// </summary>
    public const int MaxTextLength = 100;

    /// <summary>
    /// The longest reason of an exception.
    /// </summary>
    public const int MaxReasonLength = 500;

    /// <summary>
    /// The highest number of limits, and of exceptions.
    /// </summary>
    public const int MaxItems = 100;

    /// <summary>
    /// Returns a tidy copy of a plan, or <see langword="null"/> when it says nothing.
    /// </summary>
    /// <param name="plan">The plan, or <see langword="null"/>.</param>
    public static ChildTenantPlan Normalize(ChildTenantPlan plan)
    {
        if (plan is null || plan.IsEmpty)
        {
            return null;
        }

        var copy = plan.Clone();
        copy.PlanId = Trim(copy.PlanId);
        copy.PlanVersionId = Trim(copy.PlanVersionId);
        copy.Name = Trim(copy.Name);
        copy.FeatureProfile = Trim(copy.FeatureProfile);
        copy.ManagedBy = Trim(copy.ManagedBy);

        foreach (var exception in copy.Exceptions)
        {
            exception.Kind = Trim(exception.Kind);
            exception.Reason = Trim(exception.Reason);
            exception.GrantedBy = Trim(exception.GrantedBy);
        }

        return copy;
    }

    /// <summary>
    /// Returns whether everything but the feature profile of a plan can be written.
    /// </summary>
    /// <param name="plan">The plan.</param>
    public static bool IsValid(ChildTenantPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        return IsText(plan.PlanId, MaxTextLength) &&
            IsText(plan.PlanVersionId, MaxTextLength) &&
            IsText(plan.Name, MaxTextLength) &&
            IsText(plan.ManagedBy, MaxTextLength) &&
            plan.Limits.Count <= MaxItems &&
            plan.Exceptions.Count <= MaxItems &&
            plan.Limits.All(limit => IsKind(limit.Key) && limit.Value >= 0) &&
            plan.Exceptions.All(exception => IsKind(exception.Kind) &&
                exception.Limit >= 0 &&
                exception.EndsOn != default &&
                !string.IsNullOrEmpty(exception.Reason) &&
                IsText(exception.Reason, MaxReasonLength) &&
                IsText(exception.GrantedBy, MaxReasonLength));
    }

    /// <summary>
    /// Returns whether a text can be the kind of a limit. It is part of a settings key, so it holds no colon.
    /// </summary>
    /// <param name="kind">The kind.</param>
    public static bool IsKind(string kind)
        => !string.IsNullOrEmpty(kind) && KindRegex().IsMatch(kind);

    private static bool IsText(string value, int maxLength)
        => value is null || (value.Length <= maxLength && !value.Any(char.IsControl));

    private static string Trim(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9.-]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex KindRegex();
}

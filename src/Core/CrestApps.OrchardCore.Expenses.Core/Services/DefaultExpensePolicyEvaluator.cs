using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;

namespace CrestApps.OrchardCore.Expenses.Core.Services;

/// <summary>
/// Checks an item against the policies that apply to it: those of its category or of every category, for every role
/// or one of its person's. Amounts compare in the report's currency; the receipt threshold of the category applies
/// as well as the policy's.
/// </summary>
public sealed class DefaultExpensePolicyEvaluator : IExpensePolicyEvaluator
{
    private readonly ExpensePolicyStore _policies;
    private readonly ExpenseCategoryStore _categories;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultExpensePolicyEvaluator"/> class.
    /// </summary>
    /// <param name="policies">The policy store.</param>
    /// <param name="categories">The category store.</param>
    public DefaultExpensePolicyEvaluator(ExpensePolicyStore policies, ExpenseCategoryStore categories)
    {
        _policies = policies;
        _categories = categories;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> EvaluateAsync(ExpenseReport report, ExpenseItem item, IReadOnlyCollection<string> roleNames, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(item);

        var category = string.IsNullOrEmpty(item.CategoryId) ? null : await _categories.FindByIdAsync(item.CategoryId, cancellationToken);
        var policies = await _policies.ListEnabledAsync(cancellationToken);

        return Evaluate(report, item, category, policies, roleNames);
    }

    /// <summary>
    /// Checks an item against policies, without a database.
    /// </summary>
    /// <param name="report">The report the item is on.</param>
    /// <param name="item">The item.</param>
    /// <param name="category">Its category, or <see langword="null"/>.</param>
    /// <param name="policies">The enabled policies.</param>
    /// <param name="roleNames">The roles of the report's person.</param>
    /// <returns>The findings.</returns>
    public static IReadOnlyList<string> Evaluate(ExpenseReport report, ExpenseItem item, ExpenseCategory category, IEnumerable<ExpensePolicy> policies, IReadOnlyCollection<string> roleNames)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(item);

        var roles = new HashSet<string>(roleNames ?? [], StringComparer.OrdinalIgnoreCase);
        var flags = new List<string>();
        var hasReceipt = !string.IsNullOrEmpty(item.ReceiptAttachmentId);

        if (category?.ReceiptRequiredAbove is { } categoryThreshold && item.ConvertedAmount > categoryThreshold && !hasReceipt)
        {
            flags.Add(ExpensesConstants.PolicyFlags.ReceiptMissing);
        }

        foreach (var policy in policies ?? [])
        {
            if (!policy.Enabled
                || !string.IsNullOrEmpty(policy.CategoryId) && !string.Equals(policy.CategoryId, item.CategoryId, StringComparison.Ordinal)
                || policy.RoleNames is { Count: > 0 } && !policy.RoleNames.Any(roles.Contains))
            {
                continue;
            }

            if (policy.LimitPerItem is { } itemLimit && item.ConvertedAmount > itemLimit)
            {
                flags.Add(ExpensesConstants.PolicyFlags.OverItemLimit);
            }

            if (policy.LimitPerDay is { } dayLimit)
            {
                var sameDay = (report.Items ?? [])
                    .Where(other => !string.Equals(other.Id, item.Id, StringComparison.Ordinal)
                        && other.Date == item.Date
                        && other.Status != ExpenseItemStatus.Rejected
                        && (string.IsNullOrEmpty(policy.CategoryId) || string.Equals(other.CategoryId, policy.CategoryId, StringComparison.Ordinal)))
                    .Sum(other => other.ConvertedAmount);

                if (sameDay + item.ConvertedAmount > dayLimit)
                {
                    flags.Add(ExpensesConstants.PolicyFlags.OverDailyLimit);
                }
            }

            if (policy.ReceiptRequiredAbove is { } threshold && item.ConvertedAmount > threshold && !hasReceipt)
            {
                flags.Add(ExpensesConstants.PolicyFlags.ReceiptMissing);
            }

            if (policy.AllowedCurrencies is { Count: > 0 } && !policy.AllowedCurrencies.Contains(item.Currency ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            {
                flags.Add(ExpensesConstants.PolicyFlags.CurrencyNotAllowed);
            }
        }

        return [.. flags.Distinct(StringComparer.Ordinal)];
    }
}

using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// The employers as payers of income: a rule is needed when an active employer is registered where its tax is collected,
/// for its kind of tax, and hasn't recorded that the tax is calculated elsewhere on that day.
/// </summary>
public sealed class EmployerIncomeTaxPayerSource : IIncomeTaxPayerSource
{
    private readonly EmployerStore _store;
    private IReadOnlyList<Employer> _employers;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmployerIncomeTaxPayerSource"/> class.
    /// </summary>
    /// <param name="store">The employers.</param>
    public EmployerIncomeTaxPayerSource(EmployerStore store)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<bool> NeedsAsync(IncomeTaxRule rule, DateOnly payDate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);

        _employers ??= await _store.ListAsync(cancellationToken);

        return _employers.Any(employer => employer.Status == EmployerStatus.Active
            && IsRegisteredFor(employer, rule)
            && employer.TaxExceptionOn(rule.Jurisdiction, rule.TaxCode, payDate) is null);
    }

    /// <summary>
    /// Gets whether an employer is registered where a rule's tax is collected, for its kind of tax.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="rule">The rule.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsRegisteredFor(Employer employer, IncomeTaxRule rule)
    {
        ArgumentNullException.ThrowIfNull(employer);
        ArgumentNullException.ThrowIfNull(rule);

        var collector = rule.CollectedBy ?? rule.Jurisdiction;

        return (employer.Registrations ?? []).Any(registration => string.Equals(registration.Jurisdiction, collector, StringComparison.OrdinalIgnoreCase)
            && (registration.Categories is not { Count: > 0 } || registration.Categories.Contains(rule.Category, StringComparer.OrdinalIgnoreCase)));
    }
}

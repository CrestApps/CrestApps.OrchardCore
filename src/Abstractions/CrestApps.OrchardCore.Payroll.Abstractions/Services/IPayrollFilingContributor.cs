using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Adds to a filing after its form is worked out: a schedule that goes with the form, or a note. It is called for every
/// form, each time a draft is prepared, and leaves the ones it isn't about alone.
/// </summary>
public interface IPayrollFilingContributor
{
    /// <summary>
    /// Adds to a filing.
    /// </summary>
    /// <param name="context">The filing, its boxes filled, and what it was prepared from.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ContributeAsync(PayrollFilingContext context, CancellationToken cancellationToken = default);
}

/// <summary>
/// Adds taxes an employer owes that no pay statement has a line for, such as a yearly credit reduction, to the liability
/// periods.
/// </summary>
public interface ITaxLiabilityContributor
{
    /// <summary>
    /// Lists the taxes owed on days in a span.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The taxes.</returns>
    Task<IReadOnlyList<AddedTaxLiability>> ListAsync(Employer employer, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}

/// <summary>
/// A tax an employer owes that no pay statement has a line for.
/// </summary>
/// <param name="Jurisdiction">The jurisdiction it is owed to.</param>
/// <param name="Group">The deposit group, such as Unemployment.</param>
/// <param name="Day">The day it is owed for, which says the deposit period.</param>
/// <param name="Amount">The amount the employer pays.</param>
public sealed record AddedTaxLiability(string Jurisdiction, string Group, DateOnly Day, decimal Amount);

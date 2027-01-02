using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Finds the filing an amendment corrects. Its people are listed with the amendment's, so one of another employer, such
/// as a recipe may name, is never read.
/// </summary>
public static class PayrollFilingAmendments
{
    /// <summary>
    /// Finds the filing another one amends.
    /// </summary>
    /// <param name="filings">The filings.</param>
    /// <param name="filing">The amendment.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The filing, or <see langword="null"/> when it amends none of the same employer, form and period.</returns>
    public static async Task<PayrollFiling> FindAmendedAsync(this IPayrollFilingManager filings, PayrollFiling filing, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filings);
        ArgumentNullException.ThrowIfNull(filing);

        return !string.IsNullOrEmpty(filing.AmendsId) && await filings.FindByIdAsync(filing.AmendsId, cancellationToken) is { } amended && MayAmend(filing, amended)
            ? amended
            : null;
    }

    /// <summary>
    /// Says whether a filing is of the same employer, form and period as another.
    /// </summary>
    /// <param name="filing">The amendment.</param>
    /// <param name="amended">The filing it names.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool MayAmend(PayrollFiling filing, PayrollFiling amended)
    {
        ArgumentNullException.ThrowIfNull(filing);
        ArgumentNullException.ThrowIfNull(amended);

        return amended.EmployerId == filing.EmployerId
            && amended.Year == filing.Year
            && amended.Quarter == filing.Quarter
            && string.Equals(amended.Form, filing.Form, StringComparison.OrdinalIgnoreCase);
    }
}

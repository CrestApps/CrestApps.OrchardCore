using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Manages the layouts of the agencies' files.
/// </summary>
public interface IPayrollFileLayoutManager : ICatalogManager<PayrollFileLayout>
{
    /// <summary>
    /// Lists every record.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    Task<IReadOnlyList<PayrollFileLayout>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the layout of a file for a year.
    /// </summary>
    /// <param name="format">The kind of file.</param>
    /// <param name="file">Whose file it is, such as US-OH.</param>
    /// <param name="year">The year.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The layout, or <see langword="null"/>.</returns>
    Task<PayrollFileLayout> FindForAsync(PayrollFileLayoutFormat format, string file, int year, CancellationToken cancellationToken = default);
}

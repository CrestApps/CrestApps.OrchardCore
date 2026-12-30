namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// Says which jurisdictions the site pays taxes on income to, such as those Payroll's employers are registered with, so
/// the tax pages offer what concerns the site first. A module that pays income registers one.
/// </summary>
public interface IIncomeTaxJurisdictionProvider
{
    /// <summary>
    /// Lists the jurisdictions in use.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The codes, such as US and US-MI.</returns>
    Task<IReadOnlyCollection<string>> ListAsync(CancellationToken cancellationToken = default);
}

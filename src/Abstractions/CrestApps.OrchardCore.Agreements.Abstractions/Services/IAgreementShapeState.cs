using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Keeps the verification reports of the steps that write agreements' new shape beside the old one (decision D-19), so
/// readers know which shape to trust: until a step is verified, an agreement that has both reads the old one.
/// </summary>
public interface IAgreementShapeState
{
    /// <summary>
    /// Gets whether the step that writes entitlements from agreements' earlier hours has verified the balances.
    /// </summary>
    /// <returns>Whether entitlements written beside earlier hours are read.</returns>
    Task<bool> EntitlementsVerifiedAsync();

    /// <summary>
    /// Gets whether the step that writes coverage rules from the terms other modules keep has verified its work.
    /// </summary>
    /// <returns>Whether coverage rules written beside earlier terms are read.</returns>
    Task<bool> CoverageVerifiedAsync();

    /// <summary>
    /// Gets the last report of the entitlements step.
    /// </summary>
    /// <returns>The report, or <see langword="null"/> before the step ran.</returns>
    Task<AgreementEntitlementsReport> GetEntitlementsReportAsync();

    /// <summary>
    /// Gets the last report of the coverage step.
    /// </summary>
    /// <returns>The report, or <see langword="null"/> before the step ran.</returns>
    Task<AgreementCoverageReport> GetCoverageReportAsync();

    /// <summary>
    /// Keeps the report of a run of the entitlements step; a verified report switches the readers to entitlements.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <returns>A task.</returns>
    Task SaveEntitlementsReportAsync(AgreementEntitlementsReport report);

    /// <summary>
    /// Keeps the report of a run of the coverage step; a verified report switches the readers to coverage rules.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <returns>A task.</returns>
    Task SaveCoverageReportAsync(AgreementCoverageReport report);
}

/// <summary>
/// Hears about the verification reports of the agreements' migration steps, for example to tell administrators.
/// </summary>
public interface IAgreementShapeReportObserver
{
    /// <summary>
    /// Called after a step's run with its report.
    /// </summary>
    /// <param name="step">The step's name.</param>
    /// <param name="verified">Whether the step verified its work.</param>
    /// <param name="summary">A one-line summary of the report.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ReportedAsync(string step, bool verified, string summary, CancellationToken cancellationToken = default);
}

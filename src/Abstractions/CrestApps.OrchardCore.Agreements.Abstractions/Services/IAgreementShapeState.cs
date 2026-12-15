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
    /// <param name="result">What the step read, wrote and found different.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ReportedAsync(AgreementShapeStepResult result, CancellationToken cancellationToken = default);
}

/// <summary>
/// The outcome of a run of one of the agreements' migration steps.
/// </summary>
public sealed class AgreementShapeStepResult
{
    /// <summary>
    /// Gets or sets the step's name.
    /// </summary>
    public string Step { get; set; }

    /// <summary>
    /// Gets or sets whether the step verified its work.
    /// </summary>
    public bool Verified { get; set; }

    /// <summary>
    /// Gets or sets how many agreements the step read.
    /// </summary>
    public int Read { get; set; }

    /// <summary>
    /// Gets or sets how many agreements the step wrote.
    /// </summary>
    public int Written { get; set; }

    /// <summary>
    /// Gets or sets how many agreements (or checks of them) came out different from what they were before.
    /// </summary>
    public int Different { get; set; }

    /// <summary>
    /// Gets or sets a one-line technical summary of the report, for the log.
    /// </summary>
    public string Summary { get; set; }

    /// <summary>
    /// Gets whether an administrator should hear about the run: it changed agreements, or it found differences or
    /// could not verify agreements it read. A run on a site without agreements to change never needs attention.
    /// </summary>
    public bool NeedsAttention
        => Written > 0 || Different > 0 || (!Verified && Read > 0);
}

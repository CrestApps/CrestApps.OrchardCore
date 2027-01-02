namespace CrestApps.OrchardCore.Subscriptions.Jobs;

/// <summary>
/// When <see cref="ProvisionTenantsJob"/> next looks through the abandoned jobs for sites that exist. A job is created for
/// each of its runs, so it is kept here. A server looks once after it starts.
/// </summary>
public sealed class UnrecordedSitesSchedule
{
    /// <summary>
    /// Gets or sets the time of the next look.
    /// </summary>
    public DateTime NextUtc { get; set; }
}

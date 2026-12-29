using System.Globalization;
using CrestApps.OrchardCore.Subscriptions.Core.Indexes;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Marks the sold sites billing had disabled before the upgrade, so each comes back once its customer pays.
/// </summary>
/// <remarks>
/// Billing switches a site back on only when it recorded that it took the site down. An earlier version disabled the site
/// of a subscription that stopped being current without recording it, so those sites stayed off after the customer paid. A
/// disabled site whose subscription isn't current is taken for one billing disabled. One whose subscription is current was
/// disabled by a person and stays off. The mark is kept in two places, the site's settings and its job, and a run that
/// stopped between them is finished by the next one, so the step is safe to repeat.
/// </remarks>
public sealed class SuspendedSitesUpgradeStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Subscriptions.SuspendedSites";

    private const int BatchSize = 100;

    private readonly ISession _session;
    private readonly ITenantProvisioningJobStore _jobStore;
    private readonly TenantProvisioningFollowUp _followUp;
    private readonly IShellHost _shellHost;
    private readonly ShellSettings _shellSettings;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SuspendedSitesUpgradeStep"/> class.
    /// </summary>
    /// <param name="session">The session the jobs are read with.</param>
    /// <param name="jobStore">The provisioning jobs, which record billing's disable.</param>
    /// <param name="followUp">Finds the subscription a site belongs to.</param>
    /// <param name="shellHost">The shell host.</param>
    /// <param name="shellSettings">The settings of the tenant this code runs on.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public SuspendedSitesUpgradeStep(
        ISession session,
        ITenantProvisioningJobStore jobStore,
        TenantProvisioningFollowUp followUp,
        IShellHost shellHost,
        ShellSettings shellSettings,
        IClock clock,
        ILogger<SuspendedSitesUpgradeStep> logger)
    {
        _session = session;
        _jobStore = jobStore;
        _followUp = followUp;
        _shellHost = shellHost;
        _shellSettings = shellSettings;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // Only the default tenant hosts other tenants.
        if (!_shellSettings.IsDefaultShell())
        {
            return true;
        }

        // A site finished meanwhile can only push the ones not read yet further on, so none is missed.
        var read = int.TryParse(context.Cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cursor) ? cursor : 0;
        var jobs = (await _session
            .Query<TenantProvisioningJob, TenantProvisioningJobIndex>(
                index => index.Status == TenantProvisioningStatus.Succeeded,
                collection: SubscriptionConstants.TenantProvisioningCollectionName)
            .OrderBy(index => index.CreatedUtc)
            .ThenBy(index => index.ItemId)
            .Skip(read)
            .Take(BatchSize)
            .ListAsync(cancellationToken)).ToArray();

        foreach (var job in jobs)
        {
            await MarkAsync(job, cancellationToken);
        }

        context.Cursor = (read + jobs.Length).ToString(CultureInfo.InvariantCulture);

        return jobs.Length < BatchSize;
    }

    private async Task MarkAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(job.TenantName) ||
            string.Equals(job.TenantName, ShellSettings.DefaultShellName, StringComparison.OrdinalIgnoreCase) ||
            !_shellHost.TryGetSettings(job.TenantName, out var settings) ||
            !settings.IsDisabled())
        {
            return;
        }

        // A name sold again belongs to the newest job. Read here, because committing the site before this one detached the
        // jobs of the batch from the session.
        var newest = await _jobStore.GetByTenantNameAsync(settings.Name, cancellationToken);

        if (newest is null || !string.Equals(newest.ItemId, job.ItemId, StringComparison.Ordinal))
        {
            return;
        }

        var marked = !string.IsNullOrEmpty(settings[SubscriptionConstants.SuspendedBySubscriptionSetting]);

        // Paying switches the site back on only when both the settings and the job say billing took it down.
        if (marked && !string.IsNullOrEmpty(newest.SuspendedTenantVersionId))
        {
            return;
        }

        var subscriptions = await _followUp.FindSubscriptionsAsync(newest, cancellationToken);

        if (subscriptions.Count == 0 || subscriptions.Any(subscription => subscription.IsCurrent(_clock.UtcNow)))
        {
            return;
        }

        if (!marked)
        {
            settings[SubscriptionConstants.SuspendedBySubscriptionSetting] = "true";
            await _shellHost.UpdateShellSettingsAsync(settings);
        }

        // The shell host gave the settings their new version as it saved them, at once. The job is committed at once too, so a
        // later site that fails doesn't take this one's record with it.
        newest.SuspendedTenantVersionId = settings.VersionId;
        await _jobStore.UpdateAsync(newest, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Tenant '{TenantName}' was disabled by billing before the upgrade. It comes back when its subscription is paid.", settings.Name);
        }
    }
}

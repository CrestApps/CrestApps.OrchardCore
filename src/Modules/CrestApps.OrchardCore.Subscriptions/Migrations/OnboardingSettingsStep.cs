using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Indexes;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Subscriptions.Migrations;

/// <summary>
/// Turns on the onboarding settings that the sites a store completed before show it needs, now that they are off for new
/// stores (<see cref="SubscriptionOnboardingUpgrade"/>): first, when asked for, what buyers could choose, then sites on a
/// prefix of the store's own address, which depends on it.
/// </summary>
/// <remarks>
/// It only reads the sites, so its first run, which is part of the tenant's activation, normally reads all of them and decides
/// before the store answers. The settings are the operator's from then on (<see cref="OnboardingSettingsUpgrade"/>). A run
/// that is stopped goes on where it was, and decides nothing when somebody changed the settings meanwhile, on their page or
/// with a recipe.
/// </remarks>
internal sealed class OnboardingSettingsStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "Subscriptions.OnboardingSettings";

    /// <summary>
    /// The data that has the step look at what buyers could choose first.
    /// </summary>
    public const string BuyerChoices = "BuyerChoices";

    /// <summary>
    /// The data that keeps the settings the upgrade began with (<see cref="Describe"/>).
    /// </summary>
    public const string SettingsKey = "Settings";

    /// <summary>
    /// The value of <see cref="SettingsKey"/> when the settings could not be read as the upgrade began. Whoever repairs them
    /// chooses them, so the step leaves them as they are.
    /// </summary>
    public const string Unreadable = "Unreadable";

    // The data that keeps, between runs, what the sites read so far were sold with.
    private const string SoldKey = "Sold";

    // How long one run reads sites; a run in the background goes on with the rest.
    private static readonly TimeSpan _maxTime = TimeSpan.FromSeconds(10);

    private readonly ISession _session;
    private readonly ISiteService _siteService;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="OnboardingSettingsStep"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    /// <param name="siteService">The site service, which holds the onboarding settings.</param>
    /// <param name="logger">The logger a site's record that can't be read is logged to.</param>
    public OnboardingSettingsStep(ISession session, ISiteService siteService, ILogger<OnboardingSettingsStep> logger)
    {
        _session = session;
        _siteService = siteService;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <summary>
    /// Gets how many completed sites one run reads.
    /// </summary>
    internal int BatchSize { get; init; } = int.MaxValue;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var current = await _siteService.GetSiteSettingsAsync();

        if (!current.GetOrCreate<OnboardingSettingsUpgrade>().Done)
        {
            if (context.Data.TryGetValue(SettingsKey, out var began) && began == Unreadable)
            {
                await CompleteAsync(await _siteService.LoadSiteSettingsAsync());
                context.Data.Clear();

                return true;
            }

            context.Data.TryAdd(SettingsKey, Describe(current.GetOrCreate<SubscriptionOnboardingSettings>()));

            var sold = context.Data.TryGetValue(SoldKey, out var kept) ? Enum.Parse<SoldSiteAddresses>(kept) : SoldSiteAddresses.None;

            var readAll = await CatalogIndexBackfill.RunBatchAsync<TenantProvisioningJob, TenantProvisioningJobIndex>(
                _session,
                SubscriptionConstants.TenantProvisioningCollectionName,
                context,
                job =>
                {
                    sold |= SubscriptionOnboardingUpgrade.GetSoldAddresses(job);

                    return false;
                },
                _logger,
                index => index.Status == TenantProvisioningStatus.Succeeded,
                BatchSize,
                _maxTime,
                cancellationToken);

            if (!readAll)
            {
                context.Data[SoldKey] = sold.ToString();

                return false;
            }

            await DecideAsync(sold, context.Data);
        }

        context.Data.Clear();

        return true;
    }

    private async Task DecideAsync(SoldSiteAddresses sold, IDictionary<string, string> data)
    {
        var site = await _siteService.LoadSiteSettingsAsync();
        var settings = site.GetOrCreate<SubscriptionOnboardingSettings>();

        if (data[SettingsKey] == Describe(settings))
        {
            // What buyers could choose comes first: whether custom domains are on decides about sites on the store's address.
            if (data.ContainsKey(BuyerChoices))
            {
                SubscriptionOnboardingUpgrade.Apply(settings, sold);
            }

            SubscriptionOnboardingUpgrade.KeepPrefixSitesOnStoreHost(settings, sold);
            site.Put(settings);
        }

        await CompleteAsync(site);
    }

    private Task CompleteAsync(ISite site)
    {
        site.Put(new OnboardingSettingsUpgrade { Done = true });

        return _siteService.UpdateSiteSettingsAsync(site);
    }

    /// <summary>
    /// Describes the settings this step changes, and the ones it decides by.
    /// </summary>
    /// <param name="settings">The onboarding settings.</param>
    /// <returns>A text that differs when one of them does.</returns>
    public static string Describe(SubscriptionOnboardingSettings settings)
        => $"{settings.AllowCustomPrefix}|{settings.AllowCustomDomains}|{settings.AllowPrefixOnStoreHost}|{settings.HasReservedHosts()}|{!string.IsNullOrWhiteSpace(settings.BaseDomain)}";
}

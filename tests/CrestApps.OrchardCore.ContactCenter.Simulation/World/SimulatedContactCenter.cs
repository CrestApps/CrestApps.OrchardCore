using System.Globalization;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.Telephony;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The contact center every run starts with: a campaign, a queue that is called at one number, and enough agents.
/// </summary>
public static class SimulatedContactCenter
{
    /// <summary>
    /// The most agents a run can have.
    /// </summary>
    public const int MaximumAgents = 30;

    /// <summary>The largest share of answered calls nobody may be there for, in percent.</summary>
    public const double MaximumAbandonedPercent = 3;

    /// <summary>The id of the campaign.</summary>
    public const string CampaignId = "simulated-campaign";

    /// <summary>The id of the queue callers wait in.</summary>
    public const string QueueId = "simulated-queue";

    /// <summary>The id of what an agent closes a call with.</summary>
    public const string DispositionId = "simulated-done";

    /// <summary>The id of the dialer profile.</summary>
    public const string ProfileId = "simulated-profile";

    /// <summary>
    /// Gets the id of an agent.
    /// </summary>
    /// <param name="number">Which agent: 1 and up.</param>
    /// <returns>The id.</returns>
    public static string GetAgentId(int number)
        => $"agent-{number.ToString("00", CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Gets the user id of an agent.
    /// </summary>
    /// <param name="number">Which agent: 1 and up.</param>
    /// <returns>The user id.</returns>
    public static string GetUserId(int number)
        => $"user-{number.ToString("00", CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Creates it all.
    /// </summary>
    /// <param name="services">The services of the site.</param>
    /// <param name="providerName">The provider that places the calls.</param>
    public static async Task CreateAsync(IServiceProvider services, string providerName)
    {
        ArgumentNullException.ThrowIfNull(services);

        await CreateAsync(services.GetRequiredService<ICatalogManager<OmnichannelDisposition>>(), DispositionId, item => item.Name = "Done");

        await CreateAsync(services.GetRequiredService<ICatalogManager<OmnichannelCampaign>>(), CampaignId, item =>
        {
            item.DisplayText = "Simulated campaign";
            item.Channel = "Phone";

            // An informational call needs no consent in writing, so most calls of a run go out. Runs about the rules
            // themselves choose another purpose.
            item.ContactPurpose = ConsentPurposes.Informational;
            item.ContactPurposeSetBy = "Simulator";
        });

        await CreateAsync(services.GetRequiredService<IActivityQueueManager>(), QueueId, item =>
        {
            item.Name = "Simulated queue";
            item.ReservationTimeoutSeconds = 20;
            item.MaxWaitSeconds = 300;
            item.MaxWaitAction = QueueMaxWaitAction.None;
        });

        await CreateAsync(services.GetRequiredService<IContactCenterEntryPointManager>(), "simulated-entry", item =>
        {
            item.Name = "Simulated line";
            item.Channel = "Phone";
            item.DialedNumbers = [SimulatedVoiceProvider.OwnNumber];
            item.TargetType = EntryPointTargetType.Queue;
            item.TargetQueueId = QueueId;
        });

        // An agent may send a person on to any number, as the outbound rules allow.
        var siteService = services.GetRequiredService<ISiteService>();
        var site = await siteService.LoadSiteSettingsAsync();
        site.Alter<ContactCenterExternalTransferSettings>(item => item.AllowUnlistedNumbers = true);
        site.Alter<TelephonySettings>(item => item.DefaultProviderName = providerName);
        await siteService.UpdateSiteSettingsAsync(site);

        for (var number = 1; number <= MaximumAgents; number++)
        {
            await CreateAsync(services.GetRequiredService<IAgentProfileManager>(), GetAgentId(number), item =>
            {
                item.Name = $"Agent {number}";
                item.UserId = GetUserId(number);
                item.UserName = GetUserId(number);
                item.DisplayName = $"Agent {number}";
                item.AllowedQueueIds = [QueueId];
                item.AllowedCampaignIds = [CampaignId];
            });
        }
    }

    /// <summary>
    /// Sets the campaign of one run up.
    /// </summary>
    /// <param name="services">The services of the tenant.</param>
    /// <param name="settings">How the run dials, and what for.</param>
    /// <param name="providerName">The provider that places the calls.</param>
    public static async Task CreateCampaignAsync(IServiceProvider services, CallSettings settings, string providerName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.Sells)
        {
            var campaigns = services.GetRequiredService<ICatalogManager<OmnichannelCampaign>>();
            var campaign = await campaigns.FindByIdAsync(CampaignId);
            campaign.ContactPurpose = ConsentPurposes.Marketing;
            await campaigns.UpdateAsync(campaign);
        }

        await CreateProfileAsync(services, settings, providerName);
    }

    /// <summary>
    /// Confirms every calling rule, as if somebody had read them all.
    /// </summary>
    /// <param name="services">The services of the tenant.</param>
    public static async Task ConfirmRulesAsync(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);

        var rules = services.GetRequiredService<IOutboundRuleSetProvider>().GetRuleSet();
        var now = services.GetRequiredService<IClock>().UtcNow;

        await services.GetRequiredService<OutboundRuleConfirmationStore>().SaveAsync(
        [
            .. rules.Definitions.Select(rule => Confirm(rule.Id, rule.Hash)),
            .. rules.Jurisdictions.Select(place => Confirm(OutboundReviewStates.GetId(place), place.Hash)),
        ]);

        OutboundRuleConfirmation Confirm(string id, string hash)
            => new()
            {
                RuleId = id,
                RuleHash = hash,
                Reviewer = "Simulator",
                Reference = "Simulation",
                ReviewDue = DateOnly.FromDateTime(now).AddYears(2),
                ConfirmedUtc = now,
            };
    }

    private static Task CreateProfileAsync(IServiceProvider services, CallSettings settings, string providerName)
        => CreateAsync(services.GetRequiredService<IDialerProfileManager>(), ProfileId, item =>
        {
            item.Name = "Simulated profile";
            item.Mode = settings.Mode;
            item.ProviderName = providerName;
            item.CallerId = SimulatedVoiceProvider.OwnNumber;
            item.CallsPerAgent = settings.CallsPerAgent;
            item.MaxAttempts = settings.MaxAttempts;
            item.RetryDelayMinutes = 5;
            item.DefaultRegionCode = "US";
            item.AnsweringMachineDetection = settings.DetectsMachines ? DialerAnsweringMachineDetection.Premium : DialerAnsweringMachineDetection.Disabled;
            item.EnforceAbandonmentCap = true;
            item.MaxAbandonmentRatePercent = MaximumAbandonedPercent;
            item.SafeHarborEnabled = true;
            item.SafeHarborMessage = "This is a call from the simulator. Nobody is free to talk.";
        });

    private static async Task CreateAsync<T>(ICatalogManager<T> manager, string id, Action<T> configure)
        where T : CatalogItem
    {
        var item = await manager.NewAsync();
        item.ItemId = id;
        configure(item);
        await manager.CreateAsync(item);
    }
}

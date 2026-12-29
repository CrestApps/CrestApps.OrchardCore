using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.ContactCenter.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// Lists the campaigns and queues the caller oversees and, for a caller who may manage them, the dialer profiles and the
/// queue settings that decide how work is offered and dialed.
/// </summary>
internal sealed class ListConfigurationTool : ContactCenterAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "contactCenterListConfiguration";

    /// <summary>
    /// The section that lists the dialer profiles.
    /// </summary>
    internal const string ProfilesSection = "profiles";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "section": { "type": "string", "enum": ["all", "campaigns", "profiles", "queues"], "description": "Which part to list. Default all." },
            "name": { "type": "string", "description": "Optional. Only entries whose name contains this text." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Lists the contact center campaigns and queues the user oversees, with whether each queue is turned on and who is signed in. For a user who may manage queues it adds each queue's settings: routing strategy, offer timeout, business hours, overflow and limits. For a user who may manage the dialer it adds the dialer profiles: dialing mode, offer timeout, attempts, retry delay, pacing and calling window. Use it to find names and to answer questions about how something is configured. Answer only from the result; its notes say what was left out.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, ToolClock times, CancellationToken cancellationToken)
    {
        var section = ReadSection(arguments);

        // What the policy found the caller may read. Without it, nobody was checked for, so no setting is shown.
        var access = arguments.GetAuthorizedRecord<ConfigurationAccess>() ?? ConfigurationAccess.None;
        var filter = Read(arguments, "name");
        var names = await ContactCenterLookups.ReadQueueNamesAsync(services, cancellationToken);
        var overseen = await ContactCenterLookups.OverseenAsync(services, user, names.Keys, cancellationToken);
        var calendars = new Dictionary<string, string>(StringComparer.Ordinal);

        if (services.GetService<INamedCatalogManager<BusinessHoursSchedule>>() is { } scheduleManager)
        {
            foreach (var calendar in await scheduleManager.GetAllAsync(cancellationToken) ?? [])
            {
                calendars[calendar.ItemId] = calendar.Name;
            }
        }

        var agents = (await services.GetRequiredService<IAgentProfileManager>().GetAllAsync(cancellationToken) ?? []).ToArray();
        object campaigns = null;
        object profiles = null;
        object queues = null;
        var summary = new List<string>();
        var notes = new List<string>();

        if (section is "all" or "campaigns" && services.GetService<ICatalogManager<OmnichannelCampaign>>() is { } campaignManager)
        {
            var rows = new List<object>();

            foreach (var campaign in (await campaignManager.GetAllAsync(cancellationToken) ?? []).Where(campaign => campaign is not null && Matches(campaign.DisplayText, filter)))
            {
                var queueId = ContactCenterConstants.CampaignQueue.CreateId(campaign.ItemId);

                if (!overseen.Contains(queueId))
                {
                    continue;
                }

                var (signedIn, available, _) = ContactCenterLookups.CountAgents(agents, queueId);

                rows.Add(new
                {
                    id = campaign.ItemId,
                    name = campaign.DisplayText,
                    interactionType = campaign.InteractionType.ToString(),
                    channel = campaign.Channel,
                    signedInAgents = signedIn,
                    availableAgents = available,
                });
            }

            campaigns = Limit(rows);
            summary.Add($"{rows.Count} campaign(s)");
        }

        if (section is "all" or ProfilesSection && !access.DialerProfiles)
        {
            notes.Add("Dialer profiles are left out: seeing them needs the permission to manage the contact center dialer.");
        }
        else if (section is "all" or ProfilesSection && services.GetService<IDialerProfileManager>() is null)
        {
            notes.Add("Dialer profiles are not listed because the Outbound Dialer feature is off.");
        }
        else if (section is "all" or ProfilesSection)
        {
            var profileManager = services.GetRequiredService<IDialerProfileManager>();
            var rows = new List<object>();

            foreach (var profile in (await profileManager.GetAllAsync(cancellationToken) ?? []).Where(profile => profile is not null && Matches(profile.Name, filter)).OrderBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase))
            {
                rows.Add(new
                {
                    id = profile.ItemId,
                    profile.Name,
                    mode = profile.Mode.ToString(),
                    profile.Enabled,
                    offerTimeoutSeconds = profile.PreviewOfferTimeoutSeconds,
                    offerExtensionSeconds = profile.PreviewExtensionSeconds,
                    maxOfferExtensions = profile.MaxPreviewExtensions,
                    ringTimeoutSeconds = profile.RingTimeoutSeconds,
                    maxAttempts = profile.MaxAttempts,
                    retryDelayMinutes = profile.RetryDelayMinutes,
                    pacing = new
                    {
                        profile.CallsPerAgent,
                        profile.MaxLinesPerAgent,
                        predictiveModel = profile.PredictivePacingModel.ToString(),
                        profile.TargetAbandonmentRatePercent,
                        profile.MaxCallsInFlight,
                    },
                    abandonmentCap = new { enforced = profile.EnforceAbandonmentCap, maxPercent = profile.MaxAbandonmentRatePercent },
                    callingWindow = new
                    {
                        enforced = profile.EnforceCallingWindow,
                        calendar = profile.CallingCalendarId is null ? null : calendars.GetValueOrDefault(profile.CallingCalendarId) ?? profile.CallingCalendarId,
                        regionalCalendars = profile.RegionalCallingCalendarIds?.Count ?? 0,
                    },
                    respectDoNotCall = profile.RespectDoNotCall,
                    answeringMachineDetection = profile.AnsweringMachineDetection.ToString(),
                    provider = profile.ProviderName,
                    note = profile.Enabled ? null : "Turned off: records stamped with this profile are held back.",
                });
            }

            profiles = Limit(rows);
            summary.Add($"{rows.Count} dialer profile(s)");
        }

        if (section is "all" or "queues")
        {
            var rows = new List<object>();

            foreach (var queue in (await services.GetRequiredService<IActivityQueueManager>().GetAllAsync(cancellationToken) ?? []).Where(queue => queue is not null && Matches(queue.Name, filter)).OrderBy(queue => queue.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (!overseen.Contains(queue.ItemId))
                {
                    continue;
                }

                var (signedIn, available, _) = ContactCenterLookups.CountAgents(agents, queue.ItemId);
                var note = queue.Enabled ? null : "Turned off: it hands nobody work.";

                if (!access.QueueSettings)
                {
                    rows.Add(new { id = queue.ItemId, queue.Name, queue.Enabled, signedInAgents = signedIn, availableAgents = available, note });

                    continue;
                }

                rows.Add(new
                {
                    id = queue.ItemId,
                    queue.Name,
                    queue.Enabled,
                    routingStrategy = queue.RoutingStrategy.ToString(),
                    offerTimeoutSeconds = queue.ReservationTimeoutSeconds,
                    unansweredOfferAction = queue.UnansweredOfferAction.ToString(),
                    stickyAgent = queue.PreferStickyAgent,
                    requiredSkills = queue.RequiredSkills,
                    businessHours = queue.BusinessHoursCalendarId is null ? "always open" : calendars.GetValueOrDefault(queue.BusinessHoursCalendarId) ?? queue.BusinessHoursCalendarId,
                    afterHoursAction = queue.AfterHoursAction.ToString(),
                    maxWaitSeconds = queue.MaxWaitSeconds,
                    maxQueueSize = queue.MaxQueueSize,
                    overflowQueue = queue.OverflowQueueId is null ? null : names.GetValueOrDefault(queue.OverflowQueueId) ?? queue.OverflowQueueId,
                    signedInAgents = signedIn,
                    availableAgents = available,
                    note,
                });
            }

            if (!access.QueueSettings && rows.Count > 0)
            {
                notes.Add("Queue settings are left out: seeing them needs the permission to manage contact center queues.");
            }

            queues = Limit(rows);
            summary.Add($"{rows.Count} queue(s)");
        }

        return new
        {
            nowUtc = services.GetRequiredService<IClock>().UtcNow,
            times.TimeZone,
            verdict = summary.Count == 0 ? "Nothing matches." : $"Found {string.Join(", ", summary)}.",
            campaigns,
            profiles,
            queues,
            notes = notes.Count == 0 ? null : notes,
        };
    }

    /// <summary>
    /// Reads which part of the configuration a call asks for.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The section, in lower case; <c>all</c> when none is given.</returns>
    internal static string ReadSection(AIFunctionArguments arguments)
        => Read(arguments, "section")?.ToLowerInvariant() ?? "all";

    private static bool Matches(string value, string filter)
        => filter is null || (value?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false);
}

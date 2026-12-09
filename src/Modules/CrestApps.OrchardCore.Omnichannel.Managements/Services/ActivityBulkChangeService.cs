using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Modules;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// The bulk actions of the Manage Activities page: assign or clear the assignment, reschedule, purge, set the
/// instructions or the urgency, change the subject, the source, the dialer profile or the campaign. The page and the
/// <c>updateOmnichannelActivities</c> AI tool both run them here, with the page's rules: only activities a bulk action
/// may change, never one the dialer is dialing or an agent is on a call for, and each refusal said as a warning.
/// </summary>
public sealed class ActivityBulkChangeService
{
    private readonly IOmnichannelActivityManager _activityManager;
    private readonly ISession _session;
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ISubjectFlowSettingsService _subjectFlowSettingsService;
    private readonly IContactMethodsAccessor _contactMethods;
    private readonly IEnumerable<IActivityDialerContributor> _dialerContributors;
    private readonly ICatalogManager<OmnichannelCampaign> _campaignManager;
    private readonly ActivitySourceOptions _activitySourceOptions;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActivityBulkChangeService"/> class.
    /// </summary>
    /// <param name="activityManager">The activity manager.</param>
    /// <param name="session">The session.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="subjectFlowSettingsService">The subject flow settings service.</param>
    /// <param name="contactMethods">The contact methods accessor.</param>
    /// <param name="dialerContributors">The optional dialer contributors.</param>
    /// <param name="campaignManager">The campaign manager.</param>
    /// <param name="activitySourceOptions">The activity sources registered by the enabled features.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ActivityBulkChangeService(
        IOmnichannelActivityManager activityManager,
        ISession session,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager,
        ISubjectFlowSettingsService subjectFlowSettingsService,
        IContactMethodsAccessor contactMethods,
        IEnumerable<IActivityDialerContributor> dialerContributors,
        ICatalogManager<OmnichannelCampaign> campaignManager,
        IOptions<ActivitySourceOptions> activitySourceOptions,
        IClock clock,
        IStringLocalizer<ActivityBulkChangeService> stringLocalizer)
    {
        _activityManager = activityManager;
        _session = session;
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
        _subjectFlowSettingsService = subjectFlowSettingsService;
        _contactMethods = contactMethods;
        _dialerContributors = dialerContributors;
        _campaignManager = campaignManager;
        _activitySourceOptions = activitySourceOptions.Value;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Loads the activities with the given ids that a bulk action may change; the others are left out.
    /// </summary>
    /// <param name="itemIds">The activity ids.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The activities a bulk action may change.</returns>
    public async Task<List<OmnichannelActivity>> LoadManageableAsync(IEnumerable<string> itemIds, CancellationToken cancellationToken = default)
    {
        var activities = new List<OmnichannelActivity>();

        foreach (var itemId in itemIds ?? [])
        {
            var activity = await _activityManager.FindByIdAsync(itemId, cancellationToken);

            if (ActivityBulkRules.IsBulkManageable(activity))
            {
                activities.Add(activity);
            }
        }

        return activities;
    }

    /// <summary>
    /// Checks the action's own values, leaves out the activities on a live call, and runs the action.
    /// </summary>
    /// <param name="request">The action, its values and the activities to change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many activities were changed, the warnings, or the refusal when nothing could run.</returns>
    public async Task<ActivityBulkChangeResult> ApplyAsync(ActivityBulkChangeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var result = new ActivityBulkChangeResult();

        if (request.Action == BulkActivityAction.None)
        {
            result.Refusal = S["No action was selected."];

            return result;
        }

        ActivitySourceEntry newSourceEntry = null;

        // Only the sources no other feature owns may be set by hand. A dialer mode is set through the dialer
        // profile, and a value that is not registered at all would leave activities no screen can find again.
        if (request.Action == BulkActivityAction.ChangeSource &&
            !_activitySourceOptions.TryGetManuallyAssignableSource(request.NewSource, out newSourceEntry))
        {
            result.Refusal = S["The selected source cannot be set by hand. Choose one of the listed sources."];

            return result;
        }

        var targetCampaignId = request.Action switch
        {
            BulkActivityAction.ChangeCampaign or BulkActivityAction.ChangeDialerProfile => NormalizeId(request.CampaignId),
            _ => null,
        };

        if (targetCampaignId is not null && await _campaignManager.FindByIdAsync(targetCampaignId, cancellationToken) is null)
        {
            result.Refusal = S["The selected campaign no longer exists. Choose another one."];

            return result;
        }

        var activities = request.Activities?.Where(ActivityBulkRules.IsBulkManageable).ToList() ?? [];

        // Work the dialer is dialing, ringing an agent with, or an agent is on a call for belongs to that call until it
        // ends: purging, reassigning or requeueing it would pull the record out from under a live customer.
        result.LeftOnCall = await ActivityBulkRules.RemoveDialerWorkInFlightAsync(_dialerContributors, activities, cancellationToken);

        if (result.LeftOnCall > 0)
        {
            result.Warnings.Add(S["{0} activities were left unchanged because the dialer is dialing them or an agent is on their call right now. Try again once those calls end.", result.LeftOnCall]);
        }

        if (activities.Count == 0)
        {
            result.Refusal = S["No valid activities were found for the selected action."];

            return result;
        }

        result.Processed = request.Action switch
        {
            BulkActivityAction.Assign => await AssignAsync(activities, request.AssignToUserIds, cancellationToken),
            BulkActivityAction.Reschedule => await RescheduleAsync(activities, request.ScheduledUtc, cancellationToken),
            BulkActivityAction.Purge => await PurgeAsync(activities, request.ActorId, request.ActorUsername, cancellationToken),
            BulkActivityAction.SetInstructions => await SetInstructionsAsync(activities, request.Instructions, cancellationToken),
            BulkActivityAction.SetUrgencyLevel => await SetUrgencyLevelAsync(activities, request.UrgencyLevel, cancellationToken),
            BulkActivityAction.ChangeSubject => await ChangeSubjectAsync(activities, request.SubjectContentType, cancellationToken),
            BulkActivityAction.ClearAssignment => await ClearAssignmentAsync(activities, cancellationToken),
            BulkActivityAction.ChangeSource => await ChangeSourceAsync(activities, newSourceEntry.Source, request.InteractionType, request.ClearCurrentAssignment, result.Warnings, cancellationToken),
            BulkActivityAction.ChangeDialerProfile => await ChangeDialerProfileAsync(activities, request.DialerProfileId, targetCampaignId, result.Warnings, cancellationToken),
            BulkActivityAction.ChangeCampaign => await ChangeCampaignAsync(activities, targetCampaignId, result.Warnings, cancellationToken),
            _ => 0,
        };

        return result;
    }

    private async Task<int> AssignAsync(List<OmnichannelActivity> activities, string[] assignToUserIds, CancellationToken cancellationToken)
    {
        if (assignToUserIds is null || assignToUserIds.Length == 0)
        {
            return 0;
        }

        var users = await _session.Query<User, UserIndex>(index => index.UserId.IsIn(assignToUserIds))
            .ListAsync(cancellationToken);

        var userList = users.ToArray();

        if (userList.Length == 0)
        {
            return 0;
        }

        var now = _clock.UtcNow;
        var processedCount = 0;

        for (var i = 0; i < activities.Count; i++)
        {
            var activity = activities[i];
            var user = userList[i % userList.Length];

            activity.AssignedToId = user.UserId;
            activity.AssignedToUsername = user.UserName;
            activity.AssignedToUtc = now;
            activity.AssignmentStatus = ActivityAssignmentStatus.Assigned;
            ClearReservationState(activity);
            ApplyInitialStatus(activity, hasAssignedUser: true);

            await _activityManager.UpdateAsync(activity, cancellationToken: cancellationToken);
            processedCount++;
        }

        return processedCount;
    }

    private async Task<int> RescheduleAsync(List<OmnichannelActivity> activities, DateTime? scheduledUtc, CancellationToken cancellationToken)
    {
        if (!scheduledUtc.HasValue)
        {
            return 0;
        }

        var processedCount = 0;

        foreach (var activity in activities)
        {
            activity.ScheduledUtc = scheduledUtc.Value;
            await _activityManager.UpdateAsync(activity, cancellationToken: cancellationToken);
            processedCount++;
        }

        return processedCount;
    }

    private async Task<int> PurgeAsync(List<OmnichannelActivity> activities, string purgedById, string purgedByUsername, CancellationToken cancellationToken)
    {
        var purgedAtUtc = _clock.UtcNow;
        var processedCount = 0;

        foreach (var activity in activities)
        {
            ActivityPurgeHelper.Purge(activity, purgedAtUtc, purgedById, purgedByUsername);
            await _activityManager.UpdateAsync(activity, cancellationToken: cancellationToken);
            processedCount++;
        }

        return processedCount;
    }

    private async Task<int> SetInstructionsAsync(List<OmnichannelActivity> activities, string instructions, CancellationToken cancellationToken)
    {
        if (instructions is null)
        {
            return 0;
        }

        var processedCount = 0;

        foreach (var activity in activities)
        {
            activity.Instructions = instructions;
            await _activityManager.UpdateAsync(activity, cancellationToken: cancellationToken);
            processedCount++;
        }

        return processedCount;
    }

    private async Task<int> SetUrgencyLevelAsync(List<OmnichannelActivity> activities, ActivityUrgencyLevel? urgencyLevel, CancellationToken cancellationToken)
    {
        if (!urgencyLevel.HasValue)
        {
            return 0;
        }

        var processedCount = 0;

        foreach (var activity in activities)
        {
            activity.UrgencyLevel = urgencyLevel.Value;
            await _activityManager.UpdateAsync(activity, cancellationToken: cancellationToken);
            processedCount++;
        }

        return processedCount;
    }

    private async Task<int> ChangeSubjectAsync(List<OmnichannelActivity> activities, string newSubjectContentType, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(newSubjectContentType))
        {
            return 0;
        }

        var contentTypeDefinition = await _contentDefinitionManager.GetTypeDefinitionAsync(newSubjectContentType);

        if (contentTypeDefinition is null)
        {
            return 0;
        }

        var flowSettings = await _subjectFlowSettingsService.FindConfiguredFlowSettingsAsync(newSubjectContentType, cancellationToken);

        if (flowSettings is null)
        {
            return 0;
        }

        var processedCount = 0;

        foreach (var activity in activities)
        {
            activity.SubjectContentType = newSubjectContentType;
            activity.CampaignId = flowSettings.CampaignId;
            activity.Channel = flowSettings.Channel;
            activity.InteractionType = flowSettings.InteractionType;
            activity.ChannelEndpointId = flowSettings.ChannelEndpointId;
            activity.Subject = null;
            activity.Source = ResolveSourceForChangedSubject(activity.Source, flowSettings.InteractionType);

            var contact = await _contentManager.GetAsync(activity.ContactContentItemId, VersionOptions.Latest);

            if (contact is not null)
            {
                activity.PreferredDestination = OmnichannelHelper.GetPreferredDestenation(contact, _contactMethods.Get(contact), flowSettings.Channel);
            }

            ApplyInitialStatus(activity, hasAssignedUser: !string.IsNullOrEmpty(activity.AssignedToId));

            await _activityManager.UpdateAsync(activity, cancellationToken: cancellationToken);
            processedCount++;
        }

        return processedCount;
    }

    private async Task<int> ClearAssignmentAsync(List<OmnichannelActivity> activities, CancellationToken cancellationToken)
    {
        var processedCount = 0;

        foreach (var activity in activities)
        {
            ResetAssignment(activity);
            await _activityManager.UpdateAsync(activity, cancellationToken: cancellationToken);
            processedCount++;
        }

        return processedCount;
    }

    private async Task<int> ChangeSourceAsync(
        List<OmnichannelActivity> activities,
        string newSource,
        ActivityInteractionType? newInteractionType,
        bool clearCurrentAssignment,
        List<LocalizedString> warnings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(newSource))
        {
            return 0;
        }

        var processedCount = 0;
        var dialerContributor = _dialerContributors.FirstOrDefault();
        var leftOnCallCount = 0;
        var committed = false;
        newSource = newSource.Trim();

        foreach (var loaded in activities)
        {
            var activity = loaded;

            // Once a record was taken out of the dialer queue the unit of work was committed, and a committed session no
            // longer tracks what it loaded before, so saving an activity read earlier would store a second copy.
            if (committed)
            {
                activity = await _activityManager.FindByIdAsync(loaded.ItemId, cancellationToken);

                if (activity is null)
                {
                    continue;
                }
            }

            // A dialer record given a source the dialer does not drive leaves the dialer: it used to keep its place in the
            // campaign's dialer queue under its new label, and the dialer called it anyway.
            if (dialerContributor is not null &&
                ActivitySources.IsDialer(activity.Source) &&
                !ActivitySources.IsDialer(newSource))
            {
                var withdrawn = await dialerContributor.WithdrawAsync(activity.ItemId, cancellationToken);
                committed = true;

                if (withdrawn == ActivityDialerWithdrawResult.InFlight)
                {
                    leftOnCallCount++;

                    continue;
                }

                activity = await _activityManager.FindByIdAsync(loaded.ItemId, cancellationToken);

                if (activity is null)
                {
                    continue;
                }

                activity.DialerProfileId = null;
            }

            activity.Source = newSource;

            if (newInteractionType.HasValue)
            {
                activity.InteractionType = newInteractionType.Value;

                if (activity.InteractionType == ActivityInteractionType.Manual)
                {
                    activity.AISessionId = null;
                }
            }

            if (clearCurrentAssignment)
            {
                ResetAssignment(activity);
            }
            else if (string.IsNullOrEmpty(activity.AssignedToId))
            {
                activity.AssignmentStatus = ActivityAssignmentStatus.Available;
                ApplyInitialStatus(activity, hasAssignedUser: false);
            }

            await _activityManager.UpdateAsync(activity, cancellationToken: cancellationToken);
            processedCount++;
        }

        if (leftOnCallCount > 0)
        {
            warnings.Add(S["{0} activities were left unchanged because the dialer took them while they were being changed.", leftOnCallCount]);
        }

        return processedCount;
    }

    internal async Task<int> ChangeDialerProfileAsync(
        List<OmnichannelActivity> activities,
        string dialerProfileId,
        string targetCampaignId,
        List<LocalizedString> warnings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dialerProfileId))
        {
            return 0;
        }

        var dialerContributor = _dialerContributors.FirstOrDefault();

        if (dialerContributor is null)
        {
            return 0;
        }

        var profile = await dialerContributor.FindByIdAsync(dialerProfileId, cancellationToken);

        if (profile is null)
        {
            return 0;
        }

        // A campaign picked with the profile moves every record to it; otherwise each keeps its own.
        string CampaignOf(OmnichannelActivity activity)
            => targetCampaignId ?? NormalizeId(activity.CampaignId);

        // Dialer work waits on its campaign's queue, which is what agents sign in to, so a record without a campaign
        // cannot be dialed. It used to be relabeled with the dialer's source anyway and then sat where nothing found it.
        var withoutCampaignCount = activities.Count(activity => CampaignOf(activity) is null);

        if (withoutCampaignCount > 0)
        {
            warnings.Add(S["{0} activities have no campaign, so they cannot be dialed and were left unchanged. Pick a campaign with the dialer profile, or set their campaign first.", withoutCampaignCount]);
        }

        var processedCount = 0;
        var noDestinationCount = 0;

        foreach (var campaignActivities in activities
            .Where(activity => CampaignOf(activity) is not null)
            .GroupBy(CampaignOf, StringComparer.Ordinal))
        {
            var activityIds = campaignActivities
                .Select(activity => activity.ItemId)
                .ToHashSet(StringComparer.Ordinal);

            var conflicts = await DialerCampaignProfileGuard.FindConflictsAsync(
                dialerContributor,
                campaignActivities.Key,
                profile.ProfileId,
                activityIds,
                cancellationToken);

            if (conflicts.Count > 0)
            {
                warnings.Add(S["{0} activities were left unchanged: their campaign already has records waiting under {1}. A campaign's waiting records must all use one dialer profile, so include those records in the change or move these to another campaign.", activityIds.Count, DialerCampaignProfileGuard.Describe(conflicts)]);

                continue;
            }

            foreach (var activityId in activityIds)
            {
                // Queueing a record commits the unit of work, and a committed session no longer tracks what it loaded
                // before, so saving an activity read earlier would store a second copy. Each is read as the last commit left it.
                var activity = await _activityManager.FindByIdAsync(activityId, cancellationToken);

                if (!ActivityBulkRules.IsBulkManageable(activity))
                {
                    continue;
                }

                // The dialer calls the activity's number, which is copied from the contact when the activity is created.
                // A record loaded by hand on a subject with no phone channel has none, and one loaded for SMS or email
                // has an address the dialer cannot call, so the contact's phone number is looked up now. Those records
                // used to be queued without it, offered once, and failed with "The activity has no destination to dial".
                var destination = await ActivityDialDestinations.FindAsync(activity, _contentManager, _contactMethods);

                // Queueing a record with no number to dial only hands agents an offer that fails, so it is left as it is.
                if (string.IsNullOrWhiteSpace(destination))
                {
                    noDestinationCount++;

                    continue;
                }

                var campaignId = campaignActivities.Key;

                // A record waiting in another campaign's dialer queue moves with it. One the dialer took in the meantime
                // stays where it is: it is on a call now, and its follow-ups can be moved once it ends.
                if (!string.Equals(activity.CampaignId, campaignId, StringComparison.Ordinal))
                {
                    if (await dialerContributor.MoveToCampaignAsync(activity.ItemId, campaignId, cancellationToken) == ActivityDialerCampaignMoveResult.InFlight)
                    {
                        continue;
                    }

                    // A move commits the unit of work, so the activity is read again as that commit left it.
                    activity = await _activityManager.FindByIdAsync(activityId, cancellationToken);

                    if (!ActivityBulkRules.IsBulkManageable(activity))
                    {
                        continue;
                    }
                }

                // The profile does not own a campaign: the activity keeps its own unless one was picked with the profile.
                activity.CampaignId = campaignId;
                activity.Source = profile.ActivitySource;
                activity.DialerProfileId = profile.ProfileId;
                activity.InteractionType = ActivityInteractionType.Manual;

                // A dialer record is a phone call, as a dialer load makes it.
                activity.Channel = OmnichannelConstants.Channels.Phone;
                activity.Kind = ActivityKind.Call;
                activity.PreferredDestination = destination;
                activity.AISessionId = null;

                // The dialer offers each record to whichever agent signed in to the campaign is free, so an assignee
                // routes nothing. Keeping one left the record in that user's own list as well, where it could be
                // called by hand while the dialer offered it to someone else.
                ResetAssignment(activity);

                await _activityManager.UpdateAsync(activity, cancellationToken: cancellationToken);

                // The change used to stop at the label: a record loaded by hand was never queued for the dialer, and a
                // queued one kept its old profile, so neither was dialed under the new one. It is queued on its
                // campaign now, or keeps its place there under the new profile.
                await dialerContributor.EnqueueAsync(activity.ItemId, activity.CampaignId, profile, cancellationToken);

                processedCount++;
            }
        }

        if (noDestinationCount > 0)
        {
            warnings.Add(S["{0} activities have no number to dial, so they were left unchanged and not queued for the dialer.", noDestinationCount]);
        }

        return processedCount;
    }

    internal async Task<int> ChangeCampaignAsync(
        List<OmnichannelActivity> activities,
        string targetCampaignId,
        List<LocalizedString> warnings,
        CancellationToken cancellationToken)
    {
        var dialerContributor = _dialerContributors.FirstOrDefault();

        // Dialer work is the work tagged with a dialer profile: it waits on its campaign's queue, so its campaign moves
        // its place in the dialer too.
        var dialerActivities = activities
            .Where(activity => !string.IsNullOrWhiteSpace(activity.DialerProfileId))
            .ToList();

        var refusedIds = new HashSet<string>(StringComparer.Ordinal);

        if (dialerActivities.Count > 0)
        {
            if (targetCampaignId is null)
            {
                warnings.Add(S["{0} dialer activities were left unchanged: the dialer needs a campaign to queue them on, so they cannot be moved to no campaign.", dialerActivities.Count]);
                refusedIds.UnionWith(dialerActivities.Select(activity => activity.ItemId));
            }
            else if (dialerContributor is not null)
            {
                var profileIds = dialerActivities
                    .Select(activity => activity.DialerProfileId.Trim())
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

                if (profileIds.Length > 1)
                {
                    // A campaign's waiting records must all use one dialer profile, and these would arrive with several.
                    warnings.Add(S["{0} dialer activities were left unchanged: they use {1} different dialer profiles, and a campaign's waiting records must all use one. Move one profile's records at a time, or change their dialer profile with the campaign.", dialerActivities.Count, profileIds.Length]);
                    refusedIds.UnionWith(dialerActivities.Select(activity => activity.ItemId));
                }
                else
                {
                    var conflicts = await DialerCampaignProfileGuard.FindConflictsAsync(
                        dialerContributor,
                        targetCampaignId,
                        profileIds[0],
                        dialerActivities.Select(activity => activity.ItemId).ToHashSet(StringComparer.Ordinal),
                        cancellationToken);

                    if (conflicts.Count > 0)
                    {
                        warnings.Add(S["{0} dialer activities were left unchanged: the campaign already has records waiting under {1}. A campaign's waiting records must all use one dialer profile, so include those records in the change or pick another campaign.", dialerActivities.Count, DialerCampaignProfileGuard.Describe(conflicts)]);
                        refusedIds.UnionWith(dialerActivities.Select(activity => activity.ItemId));
                    }
                }
            }
        }

        var activityIds = activities
            .Where(activity => !refusedIds.Contains(activity.ItemId))
            .Select(activity => activity.ItemId)
            .ToArray();

        var processedCount = 0;
        var leftOnCallCount = 0;

        foreach (var activityId in activityIds)
        {
            // Moving a waiting record commits the unit of work, and a committed session no longer tracks what it loaded
            // before, so saving an activity read earlier would store a second copy. Each is read as the last commit left it.
            var activity = await _activityManager.FindByIdAsync(activityId, cancellationToken);

            if (!ActivityBulkRules.IsBulkManageable(activity) ||
                string.Equals(NormalizeId(activity.CampaignId), targetCampaignId, StringComparison.Ordinal))
            {
                continue;
            }

            if (dialerContributor is not null &&
                targetCampaignId is not null &&
                !string.IsNullOrWhiteSpace(activity.DialerProfileId))
            {
                var moved = await dialerContributor.MoveToCampaignAsync(activity.ItemId, targetCampaignId, cancellationToken);

                if (moved == ActivityDialerCampaignMoveResult.InFlight)
                {
                    leftOnCallCount++;

                    continue;
                }

                if (moved == ActivityDialerCampaignMoveResult.Moved)
                {
                    activity = await _activityManager.FindByIdAsync(activityId, cancellationToken);

                    if (activity is null)
                    {
                        continue;
                    }
                }
            }

            activity.CampaignId = targetCampaignId;

            await _activityManager.UpdateAsync(activity, cancellationToken: cancellationToken);
            processedCount++;
        }

        if (leftOnCallCount > 0)
        {
            warnings.Add(S["{0} activities were left in their campaign because the dialer took them while they were being moved.", leftOnCallCount]);
        }

        return processedCount;
    }

    /// <summary>
    /// Clears an activity's assignee and reservation and gives it the initial status of unassigned work.
    /// </summary>
    internal static void ResetAssignment(OmnichannelActivity activity)
    {
        activity.AssignedToId = null;
        activity.AssignedToUsername = null;
        activity.AssignedToUtc = null;
        activity.AssignmentStatus = ActivityAssignmentStatus.Available;
        ApplyInitialStatus(activity, hasAssignedUser: false);
        ClearReservationState(activity);
    }

    private static void ApplyInitialStatus(OmnichannelActivity activity, bool hasAssignedUser)
    {
        activity.Status = OmnichannelAutomationHelper.GetInitialActivityStatus(activity.InteractionType, hasAssignedUser);

        // Re-arming an existing activity to a due status starts a fresh automated-processing budget so a previously
        // exhausted activity is not immediately re-failed by the background processor on its first transient error.
        activity.ProcessingAttempts = 0;
    }

    private static void ClearReservationState(OmnichannelActivity activity)
    {
        activity.ReservationId = null;
        activity.ReservedById = null;
        activity.ReservedByUsername = null;
        activity.ReservedUtc = null;
        activity.ReservationExpiresUtc = null;
    }

    private static string ResolveSourceForChangedSubject(string currentSource, ActivityInteractionType interactionType)
    {
        if (interactionType == ActivityInteractionType.Automated)
        {
            return ActivitySources.Automatic;
        }

        return string.Equals(currentSource, ActivitySources.Automatic, StringComparison.Ordinal)
            ? ActivitySources.Manual
            : currentSource;
    }

    private static string NormalizeId(string id)
        => string.IsNullOrWhiteSpace(id) ? null : id.Trim();
}

/// <summary>
/// A bulk action of the Manage Activities page with its values.
/// </summary>
public sealed class ActivityBulkChangeRequest
{
    /// <summary>
    /// Gets or sets the action.
    /// </summary>
    public BulkActivityAction Action { get; set; }

    /// <summary>
    /// Gets or sets the activities to change.
    /// </summary>
    public List<OmnichannelActivity> Activities { get; set; } = [];

    /// <summary>
    /// Gets or sets the users to assign the activities to, in turn (Assign).
    /// </summary>
    public string[] AssignToUserIds { get; set; }

    /// <summary>
    /// Gets or sets the new scheduled time in UTC (Reschedule).
    /// </summary>
    public DateTime? ScheduledUtc { get; set; }

    /// <summary>
    /// Gets or sets the new instructions (SetInstructions).
    /// </summary>
    public string Instructions { get; set; }

    /// <summary>
    /// Gets or sets the new urgency (SetUrgencyLevel).
    /// </summary>
    public ActivityUrgencyLevel? UrgencyLevel { get; set; }

    /// <summary>
    /// Gets or sets the new subject content type (ChangeSubject).
    /// </summary>
    public string SubjectContentType { get; set; }

    /// <summary>
    /// Gets or sets the new source (ChangeSource).
    /// </summary>
    public string NewSource { get; set; }

    /// <summary>
    /// Gets or sets the new interaction type, if any (ChangeSource).
    /// </summary>
    public ActivityInteractionType? InteractionType { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the current assignment is cleared (ChangeSource).
    /// </summary>
    public bool ClearCurrentAssignment { get; set; }

    /// <summary>
    /// Gets or sets the new dialer profile (ChangeDialerProfile).
    /// </summary>
    public string DialerProfileId { get; set; }

    /// <summary>
    /// Gets or sets the campaign to move the activities to (ChangeCampaign, and optionally ChangeDialerProfile).
    /// </summary>
    public string CampaignId { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who runs the action (Purge).
    /// </summary>
    public string ActorId { get; set; }

    /// <summary>
    /// Gets or sets the user name of the user who runs the action (Purge).
    /// </summary>
    public string ActorUsername { get; set; }
}

/// <summary>
/// What a bulk action did.
/// </summary>
public sealed class ActivityBulkChangeResult
{
    /// <summary>
    /// Gets or sets how many activities were changed.
    /// </summary>
    public int Processed { get; set; }

    /// <summary>
    /// Gets or sets how many activities were left out because they are on a live call.
    /// </summary>
    public int LeftOnCall { get; set; }

    /// <summary>
    /// Gets the warnings about activities left unchanged.
    /// </summary>
    public List<LocalizedString> Warnings { get; } = [];

    /// <summary>
    /// Gets or sets why nothing ran, or <see langword="null"/> when the action ran.
    /// </summary>
    public LocalizedString Refusal { get; set; }
}

using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Drivers;
using CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// The rules of an activity's Create, Log Inbound and Edit pages: the scheduled fields of an activity that has not been
/// worked (subject, assignee, scheduled time, instructions, urgency, and the delivery its subject flow gives), the
/// disposition a subject offers, a scheduled outbound activity for a contact, and a finished inbound activity logged
/// with its disposition. The activity editor and the <c>createOmnichannelActivity</c> and
/// <c>updateOmnichannelActivities</c> AI tools apply them here.
/// </summary>
internal sealed class OmnichannelActivityCreationService
{
    private readonly IOmnichannelActivityManager _activityManager;
    private readonly ISubjectFlowSettingsService _subjectFlowSettingsService;
    private readonly ISourceCatalog<SubjectAction> _actionCatalog;
    private readonly ICatalog<OmnichannelDisposition> _dispositionsCatalog;
    private readonly IActivityDispositionService _activityDispositionService;
    private readonly IContentManager _contentManager;
    private readonly IContactMethodsAccessor _contactMethods;
    private readonly UserManager<IUser> _userManager;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OmnichannelActivityCreationService"/> class.
    /// </summary>
    /// <param name="activityManager">The activity manager.</param>
    /// <param name="subjectFlowSettingsService">The subject flow settings service.</param>
    /// <param name="actionCatalog">The subject action catalog.</param>
    /// <param name="dispositionsCatalog">The dispositions catalog.</param>
    /// <param name="activityDispositionService">The activity disposition service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contactMethods">The contact methods accessor.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OmnichannelActivityCreationService(
        IOmnichannelActivityManager activityManager,
        ISubjectFlowSettingsService subjectFlowSettingsService,
        ISourceCatalog<SubjectAction> actionCatalog,
        ICatalog<OmnichannelDisposition> dispositionsCatalog,
        IActivityDispositionService activityDispositionService,
        IContentManager contentManager,
        IContactMethodsAccessor contactMethods,
        UserManager<IUser> userManager,
        IClock clock,
        IStringLocalizer<OmnichannelActivityCreationService> stringLocalizer)
    {
        _activityManager = activityManager;
        _subjectFlowSettingsService = subjectFlowSettingsService;
        _actionCatalog = actionCatalog;
        _dispositionsCatalog = dispositionsCatalog;
        _activityDispositionService = activityDispositionService;
        _contentManager = contentManager;
        _contactMethods = contactMethods;
        _userManager = userManager;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Whether the contact is a lead that was converted: its new activities go on the contact it became.
    /// </summary>
    /// <param name="contact">The contact.</param>
    /// <returns><see langword="true"/> when it was converted.</returns>
    public static bool IsConvertedLead(ContentItem contact)
        => contact.TryGet<LeadPart>(out var leadPart) && leadPart.IsConverted;

    /// <summary>
    /// Applies the scheduled fields of an activity that has not been worked, as the activity editor saves them. A new
    /// activity, or one moved to another subject, takes its channel, address, interaction type, campaign and preferred
    /// destination from the subject's flow. The fields are set even when one is refused, so a form shows them again.
    /// </summary>
    /// <param name="activity">The activity.</param>
    /// <param name="fields">The fields to apply.</param>
    /// <param name="isNew">Whether the activity is being created.</param>
    /// <returns>The refused fields, named as the editor's view model names them; empty when every field is valid.</returns>
    public async Task<IReadOnlyList<ActivityFieldError>> ApplyScheduleFieldsAsync(OmnichannelActivity activity, ActivityScheduleFields fields, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(fields);

        var errors = new List<ActivityFieldError>();

        if (string.IsNullOrEmpty(fields.SubjectContentType))
        {
            errors.Add(new ActivityFieldError(nameof(EditOmnichannelActivity.SubjectContentType), S["Subject is required."]));
        }

        SubjectFlowSettings flowSettings = null;

        // Only a new activity, or one moved to another subject, takes its delivery from the subject's flow.
        var appliesFlowDelivery = OmnichannelActivityEditRules.AppliesFlowDelivery(activity, fields.SubjectContentType, isNew);

        if (!string.IsNullOrEmpty(fields.SubjectContentType))
        {
            flowSettings = await _subjectFlowSettingsService.FindConfiguredFlowSettingsAsync(fields.SubjectContentType);

            if (flowSettings is null)
            {
                errors.Add(new ActivityFieldError(nameof(EditOmnichannelActivity.SubjectContentType), S["The selected subject must be configured under 'Subject flows' before activities can be created."]));
            }
        }

        if (flowSettings is not null && appliesFlowDelivery)
        {
            var contact = await _contentManager.GetAsync(activity.ContactContentItemId, VersionOptions.Latest);

            if (!string.IsNullOrEmpty(flowSettings.Channel))
            {
                activity.PreferredDestination = OmnichannelHelper.GetPreferredDestenation(contact, _contactMethods.Get(contact), flowSettings.Channel);
            }
        }

        var assignedUser = string.IsNullOrEmpty(fields.AssignedToUserId) ? null : await _userManager.FindByIdAsync(fields.AssignedToUserId);

        if (assignedUser is null)
        {
            errors.Add(new ActivityFieldError(nameof(EditOmnichannelActivity.UserId), S["Select the user to assign the activity to."]));
        }

        if (!fields.ScheduledUtc.HasValue)
        {
            errors.Add(new ActivityFieldError(nameof(EditOmnichannelActivity.ScheduleAt), S["Schedule at field is required."]));
        }

        if (flowSettings is not null && appliesFlowDelivery)
        {
            activity.ChannelEndpointId = flowSettings.ChannelEndpointId;
            activity.InteractionType = flowSettings.InteractionType;
            activity.Channel = flowSettings.Channel;
            activity.CampaignId = flowSettings.CampaignId;
        }

        activity.SubjectContentType = fields.SubjectContentType;
        activity.Instructions = fields.Instructions?.Trim();
        activity.UrgencyLevel = fields.UrgencyLevel;

        if (activity.AssignedToId != fields.AssignedToUserId ||
            string.IsNullOrEmpty(activity.AssignedToId) ||
                !activity.AssignedToUtc.HasValue)
        {
            activity.AssignedToUtc = _clock.UtcNow;
            activity.AssignedToUsername = assignedUser?.UserName;
            activity.AssignedToId = fields.AssignedToUserId;
        }

        if (fields.ScheduledUtc.HasValue)
        {
            activity.ScheduledUtc = fields.ScheduledUtc.Value;
        }

        return errors;
    }

    /// <summary>
    /// Saves the scheduled fields of an activity that has not been worked, as its Edit page does. Nothing of the activity
    /// is changed when a field is refused.
    /// </summary>
    /// <param name="activity">The activity.</param>
    /// <param name="fields">Every field, changed or not.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refused fields; empty when the activity was saved.</returns>
    public async Task<IReadOnlyList<ActivityFieldError>> UpdateScheduledAsync(OmnichannelActivity activity, ActivityScheduleFields fields, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(fields);

        // Tried on another activity first: this one may be read again before the changes are dropped.
        var errors = await ApplyScheduleFieldsAsync(new OmnichannelActivity { SubjectContentType = activity.SubjectContentType, ContactContentItemId = activity.ContactContentItemId }, fields, isNew: false);

        if (errors.Count > 0)
        {
            return errors;
        }

        await ApplyScheduleFieldsAsync(activity, fields, isNew: false);
        await _activityManager.UpdateAsync(activity, cancellationToken: cancellationToken);

        return errors;
    }

    /// <summary>
    /// Checks a disposition for an activity, as the Complete and Edit pages do: one is required when the subject flow
    /// says so, and it must be one the activity's subject offers.
    /// </summary>
    /// <param name="activity">The activity.</param>
    /// <param name="dispositionId">The disposition, or <see langword="null"/>.</param>
    /// <returns>Why the disposition is refused, or <see langword="null"/> when it is accepted.</returns>
    public async Task<LocalizedString> ValidateDispositionAsync(OmnichannelActivity activity, string dispositionId)
    {
        ArgumentNullException.ThrowIfNull(activity);

        if (string.IsNullOrEmpty(dispositionId))
        {
            var flowSettings = await _subjectFlowSettingsService.FindConfiguredFlowSettingsAsync(activity.SubjectContentType);

            return flowSettings?.RequireDisposition == true
                ? S["The 'Disposition' field is required."]
                : null;
        }

        var disposition = await SubjectDispositionRules.FindAllowedAsync(_actionCatalog, _dispositionsCatalog, activity, dispositionId);

        return disposition is null
            ? S["The selected disposition is invalid."]
            : null;
    }

    /// <summary>
    /// Corrects the disposition of a completed activity, as its Edit page does: the disposition must be one the
    /// subject offers, and the subject actions do not run again.
    /// </summary>
    /// <param name="activity">The completed activity.</param>
    /// <param name="dispositionId">The disposition it should have been completed with.</param>
    /// <param name="notes">The notes that replace the activity's notes, or <see langword="null"/> to keep them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why the correction was refused, or <see langword="null"/> when it was saved.</returns>
    public async Task<LocalizedString> CorrectDispositionAsync(OmnichannelActivity activity, string dispositionId, string notes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(activity);

        if (activity.Status != ActivityStatus.Completed)
        {
            return S["Only a completed activity's disposition can be corrected; complete the activity instead."];
        }

        var error = await ValidateDispositionAsync(activity, dispositionId);

        if (error is not null)
        {
            return error;
        }

        activity.DispositionId = dispositionId;

        if (notes is not null)
        {
            activity.Notes = notes;
        }

        await _activityManager.UpdateAsync(activity, cancellationToken: cancellationToken);

        return null;
    }

    /// <summary>
    /// Gets the subjects a new activity of a contact can have, or why none can be added.
    /// </summary>
    /// <param name="contact">The contact or lead.</param>
    /// <param name="direction">Outbound for an activity to schedule, inbound for one to log.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The subjects, and the reason when the contact is a converted lead or no subject is set up.</returns>
    public async Task<(IReadOnlyList<ContentTypeDefinition> Subjects, LocalizedString Refusal)> FindSubjectsAsync(ContentItem contact, SubjectDirection direction, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contact);

        if (IsConvertedLead(contact))
        {
            return ([], S["This lead was converted, so new activities go on the contact it became."]);
        }

        var subjects = await _subjectFlowSettingsService.GetConfiguredSubjectTypesAsync(direction, cancellationToken);

        if (subjects.Count > 0)
        {
            return (subjects, null);
        }

        return (subjects, direction == SubjectDirection.Inbound
            ? S["There is no configured inbound subject yet. You can't log an inbound activity."]
            : S["There is no configured outbound subject yet. You can't create a scheduled activity."]);
    }

    /// <summary>
    /// Starts an activity to schedule for a contact, without saving it.
    /// </summary>
    /// <param name="contact">The contact or lead.</param>
    /// <param name="creatorId">The identifier of the user who creates it.</param>
    /// <param name="creatorUsername">The user name of the user who creates it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The activity, without its subject, schedule and assignment.</returns>
    public async Task<OmnichannelActivity> BuildScheduledAsync(ContentItem contact, string creatorId, string creatorUsername, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contact);

        var activity = await _activityManager.NewAsync(cancellationToken: cancellationToken);

        activity.ContactContentItemId = contact.ContentItemId;
        activity.ContactContentType = contact.ContentType;
        activity.Status = ActivityStatus.NotStated;
        activity.CreatedById = creatorId;
        activity.CreatedByUsername = creatorUsername;
        activity.CreatedUtc = _clock.UtcNow;

        return activity;
    }

    /// <summary>
    /// Saves an activity that came in and completes it with its disposition.
    /// </summary>
    /// <param name="request">The disposition of the new activity.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What came of completing it. The activity stays saved when that fails.</returns>
    public async Task<ActivityDispositionResult> SaveAndCompleteAsync(ActivityDispositionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        await _activityManager.CreateAsync(request.Activity, cancellationToken: cancellationToken);

        return await _activityDispositionService.ApplyAsync(request, cancellationToken);
    }

    /// <summary>
    /// Creates a scheduled outbound activity for a contact, as the contact's Create Activity page does.
    /// </summary>
    /// <param name="contact">The contact or lead.</param>
    /// <param name="fields">The scheduled fields.</param>
    /// <param name="creatorId">The id of the user who creates it.</param>
    /// <param name="creatorUsername">The user name of the user who creates it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The created activity, or why it was refused.</returns>
    public async Task<ActivityCreateResult> CreateScheduledAsync(
        ContentItem contact,
        ActivityScheduleFields fields,
        string creatorId,
        string creatorUsername,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contact);
        ArgumentNullException.ThrowIfNull(fields);

        var (outboundSubjects, refusal) = await FindSubjectsAsync(contact, SubjectDirection.Outbound, cancellationToken);

        if (refusal is not null)
        {
            return ActivityCreateResult.Refused(refusal);
        }

        // The page offers the outbound subjects only, and picks the one there is.
        if (string.IsNullOrEmpty(fields.SubjectContentType) && outboundSubjects.Count == 1)
        {
            fields.SubjectContentType = outboundSubjects[0].Name;
        }

        if (!string.IsNullOrEmpty(fields.SubjectContentType) &&
            !outboundSubjects.Any(subject => string.Equals(subject.Name, fields.SubjectContentType, StringComparison.Ordinal)))
        {
            return ActivityCreateResult.Refused(S["The subject must be one of the outbound subjects configured under 'Subject flows': {0}.", string.Join(", ", outboundSubjects.Select(subject => subject.Name))]);
        }

        var activity = await BuildScheduledAsync(contact, creatorId, creatorUsername, cancellationToken);
        var errors = await ApplyScheduleFieldsAsync(activity, fields, isNew: true);

        if (errors.Count > 0)
        {
            return ActivityCreateResult.Invalid(errors);
        }

        await _activityManager.CreateAsync(activity, cancellationToken: cancellationToken);

        return ActivityCreateResult.Created(activity);
    }

    /// <summary>
    /// Builds a finished inbound activity for a contact, assigned to and handled by the user now, with the delivery of
    /// its subject's flow, as the contact's Log Inbound Activity page does.
    /// </summary>
    /// <param name="contact">The contact or lead.</param>
    /// <param name="subjectContentType">The inbound subject, or <see langword="null"/>.</param>
    /// <param name="userId">The id of the user who logs it.</param>
    /// <param name="username">The user name of the user who logs it.</param>
    /// <returns>The activity, not stored yet.</returns>
    public async Task<OmnichannelActivity> BuildInboundAsync(ContentItem contact, string subjectContentType, string userId, string username)
    {
        ArgumentNullException.ThrowIfNull(contact);

        var now = _clock.UtcNow;
        var activity = await _activityManager.NewAsync();

        activity.ContactContentItemId = contact.ContentItemId;
        activity.ContactContentType = contact.ContentType;
        activity.ContactResolutionStatus = ContactResolutionStatus.Resolved;
        activity.Source = ActivitySources.Inbound;
        activity.Status = ActivityStatus.NotStated;
        activity.InteractionType = ActivityInteractionType.Manual;
        activity.CreatedById = userId;
        activity.CreatedByUsername = username;
        activity.CreatedUtc = now;
        activity.AssignedToId = userId;
        activity.AssignedToUsername = username;
        activity.AssignedToUtc = now;
        activity.ScheduledUtc = now;

        if (!string.IsNullOrEmpty(subjectContentType))
        {
            activity.SubjectContentType = subjectContentType;

            var flowSettings = await _subjectFlowSettingsService.FindConfiguredFlowSettingsAsync(subjectContentType);

            if (flowSettings is not null)
            {
                activity.CampaignId = flowSettings.CampaignId;
                activity.Channel = flowSettings.Channel;
                activity.InteractionType = flowSettings.InteractionType;
                activity.ChannelEndpointId = flowSettings.ChannelEndpointId;

                if (!string.IsNullOrEmpty(flowSettings.Channel))
                {
                    activity.PreferredDestination = OmnichannelHelper.GetPreferredDestenation(contact, _contactMethods.Get(contact), flowSettings.Channel);
                }
            }
        }

        return activity;
    }

    /// <summary>
    /// Logs a finished inbound activity for a contact with its disposition, as the contact's Log Inbound Activity page
    /// does: the activity is stored, completed with the disposition, and the disposition's subject actions run.
    /// </summary>
    /// <param name="contact">The contact or lead.</param>
    /// <param name="request">The subject, disposition, notes and the user who logs it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The logged activity and the follow-ups its disposition created, or why it was refused.</returns>
    public async Task<ActivityCreateResult> LogInboundAsync(ContentItem contact, InboundActivityRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contact);
        ArgumentNullException.ThrowIfNull(request);

        var (inboundSubjects, refusal) = await FindSubjectsAsync(contact, SubjectDirection.Inbound, cancellationToken);

        if (refusal is not null)
        {
            return ActivityCreateResult.Refused(refusal);
        }

        var subjectContentType = request.SubjectContentType;

        if (string.IsNullOrEmpty(subjectContentType) && inboundSubjects.Count == 1)
        {
            subjectContentType = inboundSubjects[0].Name;
        }

        if (string.IsNullOrEmpty(subjectContentType) ||
            !inboundSubjects.Any(subject => string.Equals(subject.Name, subjectContentType, StringComparison.Ordinal)))
        {
            return ActivityCreateResult.Refused(S["Select an inbound subject before logging the activity: {0}.", string.Join(", ", inboundSubjects.Select(subject => subject.Name))]);
        }

        var activity = await BuildInboundAsync(contact, subjectContentType, request.ActorId, request.ActorUsername);
        var dispositionError = await ValidateDispositionAsync(activity, request.DispositionId);

        if (dispositionError is not null)
        {
            return ActivityCreateResult.Invalid([new ActivityFieldError(nameof(OmnichannelActivity.DispositionId), dispositionError)]);
        }

        activity.DispositionId = request.DispositionId;

        var dispositionRequest = new ActivityDispositionRequest
        {
            Activity = activity,
            DispositionId = request.DispositionId,
            Notes = request.Notes,
            Source = ActivityDispositionSource.Agent,
            ActorId = request.ActorId,
            ActorDisplayName = request.ActorDisplayName,
        };

        var result = await SaveAndCompleteAsync(dispositionRequest, cancellationToken);

        if (!result.Succeeded)
        {
            return ActivityCreateResult.Refused(S["The inbound activity was saved but not completed: {0}", result.ErrorMessage], activity);
        }

        return ActivityCreateResult.Created(activity, dispositionRequest.CreatedActivities?.Values.Where(created => created is not null).ToList());
    }
}

using System.Globalization;
using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Drivers;
using CrestApps.OrchardCore.Omnichannel.Managements.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using CrestApps.Core.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Zones;
using OrchardCore.Lists.Indexes;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Users;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Controllers;

/// <summary>
/// Provides endpoints for managing activities resources.
/// </summary>
[Admin]
public sealed class ActivitiesController : Controller
{
    private readonly ISession _session;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IContentManager _contentManager;
    private readonly IDisplayManager<OmnichannelActivity> _activityDisplayManager;
    private readonly IOmnichannelActivityManager _omnichannelActivityManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IContentItemDisplayManager _contentItemDisplayManager;
    private readonly IActivityDispositionService _activityDispositionService;
    private readonly ISubjectFlowSettingsService _subjectFlowSettingsService;
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;
    private readonly INotifier _notifier;
    private readonly UserManager<IUser> _userManager;
    private readonly IDisplayNameProvider _displayNameProvider;
    private readonly IEnumerable<IActivityDialerContributor> _dialerContributors;
    private readonly IContactMethodsAccessor _contactMethods;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="ActivitiesController"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="contentItemManager">The content item manager.</param>
    /// <param name="activityDisplayManager">The activity display manager.</param>
    /// <param name="omnichannelActivityManager">The omnichannel activity manager.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="contentItemDisplayManager">The content item display manager.</param>
    /// <param name="activityDispositionService">The activity disposition service.</param>
    /// <param name="subjectFlowSettingsService">The subject flow settings service.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The local clock.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="displayNameProvider">The user display name provider.</param>
    /// <param name="dialerContributors">The optional dialer contributors.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="htmlLocalizer">The html localizer.</param>
    public ActivitiesController(
        ISession session,
        IUpdateModelAccessor updateModelAccessor,
        IContentManager contentItemManager,
        IDisplayManager<OmnichannelActivity> activityDisplayManager,
        IOmnichannelActivityManager omnichannelActivityManager,
        IAuthorizationService authorizationService,
        IContentDefinitionManager contentDefinitionManager,
        IContentItemDisplayManager contentItemDisplayManager,
        IActivityDispositionService activityDispositionService,
        ISubjectFlowSettingsService subjectFlowSettingsService,
        IClock clock,
        ILocalClock localClock,
        INotifier notifier,
        UserManager<IUser> userManager,
        IDisplayNameProvider displayNameProvider,
        IEnumerable<IActivityDialerContributor> dialerContributors,
        IContactMethodsAccessor contactMethods,
        IStringLocalizer<ActivitiesController> stringLocalizer,
        IHtmlLocalizer<ActivitiesController> htmlLocalizer)
    {
        _session = session;
        _updateModelAccessor = updateModelAccessor;
        _contentManager = contentItemManager;
        _activityDisplayManager = activityDisplayManager;
        _omnichannelActivityManager = omnichannelActivityManager;
        _authorizationService = authorizationService;
        _contentDefinitionManager = contentDefinitionManager;
        _contentItemDisplayManager = contentItemDisplayManager;
        _activityDispositionService = activityDispositionService;
        _subjectFlowSettingsService = subjectFlowSettingsService;
        _clock = clock;
        _localClock = localClock;
        _notifier = notifier;
        _userManager = userManager;
        _displayNameProvider = displayNameProvider;
        _dialerContributors = dialerContributors;
        _contactMethods = contactMethods;
        S = stringLocalizer;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Performs the activities operation.
    /// </summary>
    /// <param name="options">The options.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <param name="filterDisplayManager">The filter display manager.</param>
    [Admin("omnichannel/activities", "OmnichannelActivities")]
    public async Task<IActionResult> Activities(
        ListOmnichannelActivityFilter options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory,
        [FromServices] IDisplayManager<ListOmnichannelActivityFilter> filterDisplayManager)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.ListActivities))
        {
            return Forbid();
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        var pager = new Pager(pagerParameters, pagerOptions.Value);

        options ??= new ListOmnichannelActivityFilter();

        // Build the filter editor (this populates the filter from request parameters via the display driver)
        var header = await filterDisplayManager.UpdateEditorAsync(options, _updateModelAccessor.ModelUpdater, isNew: false);

        var scheduledResult = await _omnichannelActivityManager.PageManualScheduledAsync(userId, pager.Page, pager.PageSize, options);

        // Maintain previous route data when generating page links.
        var pagerShape = await shapeFactory.PagerAsync(pager, scheduledResult.Count, options.RouteValues);

        var contactsIds = scheduledResult.Entries.Select(x => x.ContactContentItemId)
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct()
            .ToArray();

        var userIds = scheduledResult.Entries.Select(x => x.AssignedToId)
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct()
            .ToArray();

        var contacts = await _contentManager.GetAsync(contactsIds, VersionOptions.Latest);

        var users = await _session.Query<User, UserIndex>(index => index.UserId.IsIn(userIds))
            .ListAsync();

        var entries = new List<OmnichannelActivityListEntry>();

        var contentTypeDefinitions = new Dictionary<string, ContentTypeDefinition>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in scheduledResult.Entries)
        {
            var contact = contacts.FirstOrDefault(x => x.ContentItemId == entry.ContactContentItemId);

            var contentTypeDefinition = await GetSubjectContentTypeDefinitionAsync(entry, contentTypeDefinitions);

            var user = users.FirstOrDefault(x => x.UserId == entry.AssignedToId);

            entries.Add(new OmnichannelActivityListEntry
            {
                Container = new OmnichannelActivityContainer(entry, contentTypeDefinition, contact, user),
            });
        }

        var model = new ListOmnichannelActivityContainer()
        {
            Header = header,

            // The admin-list tag builds a row per activity, in the layout (List or Grid) the site or the user picked.
            List = new AdminListContext<OmnichannelActivityListEntry>
            {
                Source = entries,
                Pager = pagerShape,
            },
        };

        return View(model);
    }

    /// <summary>
    /// Performs the activities filter post operation.
    /// </summary>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="filterDisplayManager">The filter display manager.</param>
    [HttpPost]
    [ActionName(nameof(Activities))]
    [FormValueRequired("submit.Filter")]
    [Admin("omnichannel/activities", "OmnichannelActivities")]
    public async Task<ActionResult> ActivitiesFilterPost(
        PagerParameters pagerParameters,
        [FromServices] IDisplayManager<ListOmnichannelActivityFilter> filterDisplayManager)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.ListActivities))
        {
            return Forbid();
        }

        var options = new ListOmnichannelActivityFilter();

        // Evaluate the values provided in the form post and map them to the filter result and route values.
        await filterDisplayManager.UpdateEditorAsync(options, _updateModelAccessor.ModelUpdater, isNew: false);
        AddPagerRouteValues(options.RouteValues, pagerParameters);

        return RedirectToAction(nameof(Activities), options.RouteValues);
    }

    /// <summary>
    /// Performs the list operation.
    /// </summary>
    /// <param name="contentItemId">The content item id.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    [Admin("omnichannel/activities/{contentItemId}")]
    public async Task<IActionResult> List(
        string contentItemId,
        PagerParameters pagerParameters,
        [Bind(Prefix = "s")] PagerParameters scheduledPagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        var contact = await _contentManager.GetAsync(contentItemId, VersionOptions.Published);

        if (contact is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.ListContactActivities, contact))
        {
            return Forbid();
        }

        var scheduledPager = new Pager(WithSharedPageSize(scheduledPagerParameters, pagerParameters), pagerOptions.Value);

        var scheduledResults = await _omnichannelActivityManager.PageContactManualScheduledAsync(contentItemId, scheduledPager.Page, scheduledPager.PageSize);

        var scheduledPagerShape = await shapeFactory.PagerAsync(scheduledPager, scheduledResults.Count);
        scheduledPagerShape.Properties["PagerId"] = "s.pagenum";

        var completedPager = new Pager(pagerParameters, pagerOptions.Value);

        var completedResults = await _omnichannelActivityManager.PageContactManualCompletedAsync(contentItemId, completedPager.Page, completedPager.PageSize);

        var completedPagerShape = await shapeFactory.PagerAsync(completedPager, completedResults.Count);

        var userIds = scheduledResults.Entries.Select(x => x.AssignedToId)
            .Concat(completedResults.Entries.Select(x => x.CompletedById))
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct()
            .ToArray();

        var users = await _session.Query<User, UserIndex>(index => index.UserId.IsIn(userIds))
            .ListAsync();

        var contentTypeDefinitions = new Dictionary<string, ContentTypeDefinition>(StringComparer.OrdinalIgnoreCase);

        var scheduledEntries = new List<OmnichannelActivityListEntry>();

        foreach (var scheduledActivity in scheduledResults.Entries)
        {
            var contentTypeDefinition = await GetSubjectContentTypeDefinitionAsync(scheduledActivity, contentTypeDefinitions);

            var user = users.FirstOrDefault(x => x.UserId == scheduledActivity.AssignedToId);

            scheduledEntries.Add(new OmnichannelActivityListEntry
            {
                Container = new OmnichannelActivityContainer(scheduledActivity, contentTypeDefinition, contact, user),
                GroupId = OmnichannelActivityContainerDisplayDriver.ScheduledActivityGroup,
            });
        }

        var completedEntries = new List<OmnichannelActivityListEntry>();

        foreach (var completedActivity in completedResults.Entries)
        {
            var contentTypeDefinition = await GetSubjectContentTypeDefinitionAsync(completedActivity, contentTypeDefinitions);

            var user = users.FirstOrDefault(x => x.UserId == completedActivity.CompletedById);

            completedEntries.Add(new OmnichannelActivityListEntry
            {
                Container = new OmnichannelActivityContainer(completedActivity, contentTypeDefinition, contact, user),
                GroupId = OmnichannelActivityContainerDisplayDriver.CompletedActivityGroup,
            });
        }

        // Each list is rendered by its own admin-list tag, in the layout (List or Grid) the site or the user picked.
        var model = new ListOmnichannelActivity()
        {
            ContactContentItem = contact,
            ScheduledList = new AdminListContext<OmnichannelActivityListEntry>
            {
                Source = scheduledEntries,
                Pager = scheduledPagerShape,
            },
            CompletedList = new AdminListContext<OmnichannelActivityListEntry>
            {
                Source = completedEntries,
                Pager = completedPagerShape,
            },
        };

        return View(model);
    }

    /// <summary>
    /// Lists the scheduled and completed activities of every contact in an account.
    /// </summary>
    /// <param name="contentItemId">The account content item id.</param>
    /// <param name="pagerParameters">The pager of the completed activities.</param>
    /// <param name="scheduledPagerParameters">The pager of the scheduled activities.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    [Admin("omnichannel/accounts/{contentItemId}/activities", "OmnichannelAccountActivities")]
    public async Task<IActionResult> Account(
        string contentItemId,
        PagerParameters pagerParameters,
        [Bind(Prefix = "s")] PagerParameters scheduledPagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        var account = await _contentManager.GetAsync(contentItemId, VersionOptions.Latest);

        if (account is null || !account.Has<AccountPart>())
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.ListContactActivities, account))
        {
            return Forbid();
        }

        // An account holds its contacts through the list part, so its activities are those of the items it contains.
        var memberIds = await CrmAccountActivities.GetMemberIdsAsync(_session, contentItemId);

        var scheduledPager = new Pager(WithSharedPageSize(scheduledPagerParameters, pagerParameters), pagerOptions.Value);
        var completedPager = new Pager(pagerParameters, pagerOptions.Value);

        var scheduled = await PageAccountActivitiesAsync(memberIds, completed: false, scheduledPager);
        var completed = await PageAccountActivitiesAsync(memberIds, completed: true, completedPager);

        var scheduledPagerShape = await shapeFactory.PagerAsync(scheduledPager, scheduled.Count);
        scheduledPagerShape.Properties["PagerId"] = "s.pagenum";
        var completedPagerShape = await shapeFactory.PagerAsync(completedPager, completed.Count);

        var userIds = scheduled.Entries.Select(x => x.AssignedToId)
            .Concat(completed.Entries.Select(x => x.CompletedById))
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct()
            .ToArray();

        var users = userIds.Length == 0
            ? []
            : (await _session.Query<User, UserIndex>(index => index.UserId.IsIn(userIds)).ListAsync()).ToArray();

        var contactIds = scheduled.Entries.Concat(completed.Entries)
            .Select(activity => activity.ContactContentItemId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var contacts = (await _contentManager.GetAsync(contactIds, VersionOptions.Latest))
            .ToDictionary(contact => contact.ContentItemId, StringComparer.Ordinal);

        var contentTypeDefinitions = new Dictionary<string, ContentTypeDefinition>(StringComparer.OrdinalIgnoreCase);

        var scheduledEntries = new List<OmnichannelActivityListEntry>();

        foreach (var activity in scheduled.Entries)
        {
            contacts.TryGetValue(activity.ContactContentItemId ?? string.Empty, out var contact);

            scheduledEntries.Add(new OmnichannelActivityListEntry
            {
                Container = new OmnichannelActivityContainer(
                    activity,
                    await GetSubjectContentTypeDefinitionAsync(activity, contentTypeDefinitions),
                    contact,
                    users.FirstOrDefault(x => x.UserId == activity.AssignedToId)),
                GroupId = OmnichannelActivityContainerDisplayDriver.ScheduledActivityGroup,
                ShowContact = true,
            });
        }

        var completedEntries = new List<OmnichannelActivityListEntry>();

        foreach (var activity in completed.Entries)
        {
            contacts.TryGetValue(activity.ContactContentItemId ?? string.Empty, out var contact);

            completedEntries.Add(new OmnichannelActivityListEntry
            {
                Container = new OmnichannelActivityContainer(
                    activity,
                    await GetSubjectContentTypeDefinitionAsync(activity, contentTypeDefinitions),
                    contact,
                    users.FirstOrDefault(x => x.UserId == activity.CompletedById)),
                GroupId = OmnichannelActivityContainerDisplayDriver.CompletedActivityGroup,
                ShowContact = true,
            });
        }

        // The activities of an account belong to several contacts, so each row names its contact.
        var model = new ListAccountActivitiesViewModel
        {
            Account = account,
            ScheduledList = new AdminListContext<OmnichannelActivityListEntry>
            {
                Source = scheduledEntries,
                Pager = scheduledPagerShape,
            },
            CompletedList = new AdminListContext<OmnichannelActivityListEntry>
            {
                Source = completedEntries,
                Pager = completedPagerShape,
            },
        };

        return View(model);
    }

    private static bool IsConvertedLead(ContentItem contact)
        => OmnichannelActivityCreationService.IsConvertedLead(contact);

    private Task<PageResult<OmnichannelActivity>> PageAccountActivitiesAsync(string[] contactIds, bool completed, Pager pager)
        => CrmAccountActivities.PageAsync(_session, contactIds, completed, pager.Page, pager.PageSize);

    /// <summary>
    /// Creates a new outbound (scheduled) activity.
    /// </summary>
    /// <param name="contentItemId">The content item id.</param>
    [Admin("omnichannel/activities/create/{contentItemId}")]
    public async Task<IActionResult> Create(string contentItemId)
    {
        var contact = await _contentManager.GetAsync(contentItemId, VersionOptions.Published);

        if (contact is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.EditActivity))
        {
            return Forbid();
        }

        if (IsConvertedLead(contact))
        {
            await _notifier.WarningAsync(H["This lead was converted, so new activities go on the contact it became."]);

            return RedirectToAction(nameof(List), new { contentItemId = contact.ContentItemId });
        }

        var outboundSubjects = await _subjectFlowSettingsService.GetConfiguredSubjectTypesAsync(SubjectDirection.Outbound);

        var activity = new OmnichannelActivity()
        {
            ItemId = UniqueId.GenerateId(),
            ContactContentItemId = contact.ContentItemId,
            ContactContentType = contact.ContentType,
            Status = ActivityStatus.NotStated,
            CreatedById = User.FindFirstValue(ClaimTypes.NameIdentifier),
            CreatedByUsername = User.Identity?.Name,
            CreatedUtc = _clock.UtcNow,
        };

        ViewData["Contact"] = contact;
        ViewData["HasOutboundSubjects"] = outboundSubjects.Count > 0;

        var model = await _activityDisplayManager.BuildEditorAsync(activity, _updateModelAccessor.ModelUpdater, isNew: true);

        return View(model);
    }

    /// <summary>
    /// Creates a new outbound (scheduled) activity.
    /// </summary>
    /// <param name="contentItemId">The content item id.</param>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("omnichannel/activities/create/{contentItemId}")]
    public async Task<IActionResult> CreatePost(string contentItemId)
    {
        var contact = await _contentManager.GetAsync(contentItemId, VersionOptions.Published);

        if (contact is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.EditActivity))
        {
            return Forbid();
        }

        if (IsConvertedLead(contact))
        {
            await _notifier.WarningAsync(H["This lead was converted, so new activities go on the contact it became."]);

            return RedirectToAction(nameof(List), new { contentItemId = contact.ContentItemId });
        }

        var outboundSubjects = await _subjectFlowSettingsService.GetConfiguredSubjectTypesAsync(SubjectDirection.Outbound);

        if (outboundSubjects.Count == 0)
        {
            await _notifier.WarningAsync(H["There is no configured outbound subject yet. You can't create a scheduled activity."]);

            return RedirectToAction(nameof(List), new { contentItemId = contact.ContentItemId });
        }

        var activity = await _omnichannelActivityManager.NewAsync();

        activity.ContactContentItemId = contact.ContentItemId;
        activity.ContactContentType = contact.ContentType;
        activity.Status = ActivityStatus.NotStated;
        activity.CreatedById = User.FindFirstValue(ClaimTypes.NameIdentifier);
        activity.CreatedByUsername = User.Identity?.Name;
        activity.CreatedUtc = _clock.UtcNow;

        var model = await _activityDisplayManager.UpdateEditorAsync(activity, _updateModelAccessor.ModelUpdater, isNew: true);

        if (ModelState.IsValid)
        {
            await _omnichannelActivityManager.CreateAsync(activity);
            await _notifier.SuccessAsync(H["The activity has been created successfully."]);

            return RedirectToAction(nameof(List), new { contact.ContentItemId });
        }

        ViewData["Contact"] = contact;
        ViewData["HasOutboundSubjects"] = true;

        return View(model);
    }

    /// <summary>
    /// Logs a completed inbound activity for the contact.
    /// </summary>
    /// <param name="contentItemId">The contact content item id.</param>
    /// <param name="subjectContentType">The optional selected inbound subject content type.</param>
    /// <param name="activityRules">The rules of a new activity.</param>
    [Admin("omnichannel/activities/create-inbound/{contentItemId}")]
    public async Task<IActionResult> CreateInbound(
        string contentItemId,
        string subjectContentType,
        [FromServices] OmnichannelActivityCreationService activityRules)
    {
        var contact = await _contentManager.GetAsync(contentItemId, VersionOptions.Published);

        if (contact is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.EditActivity))
        {
            return Forbid();
        }

        if (IsConvertedLead(contact))
        {
            await _notifier.WarningAsync(H["This lead was converted, so new activities go on the contact it became."]);

            return RedirectToAction(nameof(List), new { contentItemId = contact.ContentItemId });
        }

        var inboundSubjects = await _subjectFlowSettingsService.GetConfiguredSubjectTypesAsync(SubjectDirection.Inbound);

        var model = new CreateInboundActivityViewModel
        {
            ContactContentItem = contact,
            HasInboundSubjects = inboundSubjects.Count > 0,
            SubjectContentTypes = inboundSubjects.Select(x => new SelectListItem(x.DisplayName, x.Name)).ToArray(),
        };

        if (!model.HasInboundSubjects)
        {
            return View(model);
        }

        var selectedSubjectContentType = ResolveInboundSubjectContentType(subjectContentType, inboundSubjects);
        model.SubjectContentType = selectedSubjectContentType;

        var activity = await activityRules.BuildInboundAsync(contact, selectedSubjectContentType, User.FindFirstValue(ClaimTypes.NameIdentifier), User.Identity?.Name);

        var subject = string.IsNullOrEmpty(selectedSubjectContentType)
            ? null
            : await _contentManager.NewAsync(selectedSubjectContentType);

        model.Subject = subject is null
            ? null
            : await _contentItemDisplayManager.BuildEditorAsync(subject, _updateModelAccessor.ModelUpdater, isNew: true);

        model.Container = new CompleteOmnichannelActivityContainer
        {
            ContactContentItem = contact,
            Contact = await BuildContactInformationAsync(contact),
            Activity = await _activityDisplayManager.BuildEditorAsync(activity, _updateModelAccessor.ModelUpdater, isNew: true, OmnichannelConstants.CompleteActivityGroup),
        };

        return View(model);
    }

    /// <summary>
    /// Logs a completed inbound activity for the contact.
    /// </summary>
    /// <param name="contentItemId">The contact content item id.</param>
    /// <param name="subjectContentType">The selected inbound subject content type.</param>
    /// <param name="actionScheduleDates">The subject-action schedule dates submitted with the disposition.</param>
    /// <param name="actionPreparationNotes">The subject-action preparation notes submitted with the disposition.</param>
    /// <param name="activityRules">The rules of a new activity.</param>
    /// <param name="actionAddToCalendar">The subject actions whose follow-up goes on the calendar.</param>
    [HttpPost]
    [ActionName(nameof(CreateInbound))]
    [Admin("omnichannel/activities/create-inbound/{contentItemId}")]
    public async Task<IActionResult> CreateInboundPost(
        string contentItemId,
        string subjectContentType,
        [Bind(Prefix = "ActionScheduleDates")] Dictionary<string, DateTime?> actionScheduleDates,
        [Bind(Prefix = "ActionPreparationNotes")] Dictionary<string, string> actionPreparationNotes,
        [FromServices] OmnichannelActivityCreationService activityRules,
        [Bind(Prefix = "ActionAddToCalendar")] Dictionary<string, bool> actionAddToCalendar = null)
    {
        var contact = await _contentManager.GetAsync(contentItemId, VersionOptions.Published);

        if (contact is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.EditActivity))
        {
            return Forbid();
        }

        if (IsConvertedLead(contact))
        {
            await _notifier.WarningAsync(H["This lead was converted, so new activities go on the contact it became."]);

            return RedirectToAction(nameof(List), new { contentItemId = contact.ContentItemId });
        }

        var inboundSubjects = await _subjectFlowSettingsService.GetConfiguredSubjectTypesAsync(SubjectDirection.Inbound);

        if (inboundSubjects.Count == 0)
        {
            await _notifier.WarningAsync(H["There is no configured inbound subject yet. You can't log an inbound activity."]);

            return RedirectToAction(nameof(List), new { contentItemId = contact.ContentItemId });
        }

        var model = new CreateInboundActivityViewModel
        {
            ContactContentItem = contact,
            HasInboundSubjects = true,
            SubjectContentTypes = inboundSubjects.Select(x => new SelectListItem(x.DisplayName, x.Name)).ToArray(),
        };

        var isValidSubject = !string.IsNullOrEmpty(subjectContentType) &&
            inboundSubjects.Any(x => string.Equals(x.Name, subjectContentType, StringComparison.Ordinal));

        if (!isValidSubject)
        {
            ModelState.AddModelError(nameof(model.SubjectContentType), S["Select an inbound subject before logging the activity."]);
        }

        var selectedSubjectContentType = isValidSubject
            ? subjectContentType
            : ResolveInboundSubjectContentType(subjectContentType, inboundSubjects);
        model.SubjectContentType = selectedSubjectContentType;

        var activity = await activityRules.BuildInboundAsync(contact, selectedSubjectContentType, User.FindFirstValue(ClaimTypes.NameIdentifier), User.Identity?.Name);

        var subject = string.IsNullOrEmpty(selectedSubjectContentType)
            ? null
            : await _contentManager.NewAsync(selectedSubjectContentType);

        var subjectEditor = subject is null
            ? null
            : await _contentItemDisplayManager.UpdateEditorAsync(subject, _updateModelAccessor.ModelUpdater, isNew: true);
        var activityEditor = await _activityDisplayManager.UpdateEditorAsync(activity, _updateModelAccessor.ModelUpdater, isNew: true, OmnichannelConstants.CompleteActivityGroup);

        if (ModelState.IsValid)
        {
            if (subject is not null)
            {
                activity.Subject = subject;
            }

            await _omnichannelActivityManager.CreateAsync(activity);

            var result = await _activityDispositionService.ApplyAsync(new ActivityDispositionRequest
            {
                Activity = activity,
                DispositionId = activity.DispositionId,
                ActionScheduleDates = actionScheduleDates,
                ActionPreparationNotes = actionPreparationNotes,
                ActionsToCalendar = ToActionSet(actionAddToCalendar),
                Source = ActivityDispositionSource.Agent,
                ActorId = User.FindFirstValue(ClaimTypes.NameIdentifier),
                ActorDisplayName = await GetCurrentUserDisplayNameAsync(),
            });

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H["The inbound activity has been logged successfully."]);

                return RedirectToAction(nameof(List), new { contentItemId = contact.ContentItemId });
            }

            await _notifier.ErrorAsync(H["A disposition is required to complete this activity."]);
        }

        model.Subject = subjectEditor;
        model.Container = new CompleteOmnichannelActivityContainer
        {
            ContactContentItem = contact,
            Contact = await BuildContactInformationAsync(contact),
            Activity = activityEditor,
        };

        return View(model);
    }

    private static string ResolveInboundSubjectContentType(string requested, IReadOnlyList<ContentTypeDefinition> inboundSubjects)
    {
        if (!string.IsNullOrEmpty(requested) &&
            inboundSubjects.Any(subject => string.Equals(subject.Name, requested, StringComparison.Ordinal)))
        {
            return requested;
        }

        return inboundSubjects.Count == 1
            ? inboundSubjects[0].Name
            : null;
    }

    /// <summary>
    /// Performs the edit operation.
    /// </summary>
    /// <param name="id">The id.</param>
    [Admin("omnichannel/activities/edit/{id}")]
    public async Task<IActionResult> Edit(string id)
    {
        var activity = await _omnichannelActivityManager.FindByIdAsync(id);

        if (activity is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.EditActivity, activity))
        {
            return Forbid();
        }

        var subject = activity.Subject;

        if (subject is null && !string.IsNullOrEmpty(activity.SubjectContentType))
        {
            subject = await _contentManager.NewAsync(activity.SubjectContentType);
        }

        var model = new CompleteOmnichannelActivityContainer()
        {
            ContactContentItem = await _contentManager.GetAsync(activity.ContactContentItemId, VersionOptions.Latest),
            Activity = await _activityDisplayManager.BuildEditorAsync(activity, _updateModelAccessor.ModelUpdater, isNew: false),
            Subject = subject is null
                ? null
                : await _contentItemDisplayManager.BuildEditorAsync(subject, _updateModelAccessor.ModelUpdater, isNew: false),
        };

        return View(model);
    }

    /// <summary>
    /// Asynchronously performs the edit operation.
    /// </summary>
    /// <param name="id">The id.</param>
    [HttpPost]
    [ActionName(nameof(Edit))]
    [Admin("omnichannel/activities/edit/{id}")]
    public async Task<IActionResult> EditAsync(string id)
    {
        var activity = await _omnichannelActivityManager.FindByIdAsync(id);

        if (activity is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.EditActivity, activity))
        {
            return Forbid();
        }

        var subject = activity.Subject;

        if (subject is null && !string.IsNullOrEmpty(activity.SubjectContentType))
        {
            subject = await _contentManager.NewAsync(activity.SubjectContentType);
        }

        var model = new CompleteOmnichannelActivityContainer()
        {
            Activity = await _activityDisplayManager.UpdateEditorAsync(activity, _updateModelAccessor.ModelUpdater, isNew: false),
            Subject = subject is null
                ? null
                : await _contentItemDisplayManager.UpdateEditorAsync(subject, _updateModelAccessor.ModelUpdater, isNew: false),
        };

        if (ModelState.IsValid)
        {
            if (subject is not null)
            {
                activity.Subject = subject;
            }

            await _omnichannelActivityManager.UpdateAsync(activity);

            await _notifier.SuccessAsync(H["The activity has been updated successfully."]);

            return RedirectToAction(nameof(List), new { contentItemId = activity.ContactContentItemId });
        }

        model.ContactContentItem = await _contentManager.GetAsync(activity.ContactContentItemId, VersionOptions.Latest);

        return View(model);
    }

    /// <summary>
    /// Performs the complete operation.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <param name="returnUrl">The optional local URL used after completing or cancelling the activity.</param>
    [Admin("omnichannel/activities/complete/{id}")]
    public async Task<IActionResult> Complete(string id, string returnUrl)
    {
        var activity = await _omnichannelActivityManager.FindByIdAsync(id);

        if (activity is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.CompleteActivity, activity))
        {
            return await ForbidOrOwnershipLostAsync(activity, returnUrl);
        }

        // Asking for a disposition on an activity that is already finished only sets the agent up to lose their
        // work, because the submit cannot be accepted.
        if (IsAlreadyFinished(activity))
        {
            return await AlreadyFinishedAsync(returnUrl);
        }

        // Opening the screen is the agent starting on the record, so an offer that is still pending is given its full
        // time again from here; the page keeps it alive while it stays open.
        await KeepOfferAliveAsync(activity);

        var subject = activity.Subject;

        if (subject is null && !string.IsNullOrEmpty(activity.SubjectContentType))
        {
            subject = await _contentManager.NewAsync(activity.SubjectContentType);
        }

        var contact = await _contentManager.GetAsync(activity.ContactContentItemId, VersionOptions.Latest);
        var model = new CompleteOmnichannelActivityContainer()
        {
            ContactContentItem = contact,
            Contact = contact is null
                ? null
                : await BuildContactInformationAsync(contact),
            Activity = await _activityDisplayManager.BuildEditorAsync(activity, _updateModelAccessor.ModelUpdater, isNew: false, OmnichannelConstants.CompleteActivityGroup),
            Subject = subject is null
                ? null
                : await _contentItemDisplayManager.BuildEditorAsync(subject, _updateModelAccessor.ModelUpdater, isNew: false),
            ReturnUrl = GetSafeReturnUrl(returnUrl),
        };

        return View(model);
    }

    /// <summary>
    /// Asynchronously performs the complete operation.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <param name="returnUrl">The optional local URL used after completing the activity.</param>
    /// <param name="actionScheduleDates">The subject-action schedule dates submitted with the disposition.</param>
    /// <param name="actionPreparationNotes">The subject-action preparation notes submitted with the disposition.</param>
    [HttpPost]
    [ActionName(nameof(Complete))]
    [Admin("omnichannel/activities/complete/{id}")]
    public async Task<IActionResult> CompleteAsync(
        string id,
        string returnUrl,
        [Bind(Prefix = "ActionScheduleDates")] Dictionary<string, DateTime?> actionScheduleDates,
        [Bind(Prefix = "ActionPreparationNotes")] Dictionary<string, string> actionPreparationNotes,
        [Bind(Prefix = "ActionAddToCalendar")] Dictionary<string, bool> actionAddToCalendar = null)
    {
        var activity = await _omnichannelActivityManager.FindByIdAsync(id);

        if (activity is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.CompleteActivity, activity))
        {
            return await ForbidOrOwnershipLostAsync(activity, returnUrl);
        }

        // An activity that is already finished cannot be completed again, but "already done" is not "never
        // existed": answering 404 gave the agent an error page and threw away the disposition, the notes and the
        // scheduled actions they had just filled in, with nothing saying why.
        if (IsAlreadyFinished(activity))
        {
            return await AlreadyFinishedAsync(returnUrl);
        }

        var subject = activity.Subject;

        if (subject is null && !string.IsNullOrEmpty(activity.SubjectContentType))
        {
            subject = await _contentManager.NewAsync(activity.SubjectContentType);
        }

        var activityEditor = await _activityDisplayManager.UpdateEditorAsync(
            activity,
            _updateModelAccessor.ModelUpdater,
            isNew: false,
            OmnichannelConstants.CompleteActivityGroup);
        var subjectEditor = subject is null
            ? null
            : await _contentItemDisplayManager.UpdateEditorAsync(
                subject,
                _updateModelAccessor.ModelUpdater,
                isNew: false);
        var contact = await _contentManager.GetAsync(activity.ContactContentItemId, VersionOptions.Latest);

        var model = new CompleteOmnichannelActivityContainer()
        {
            ContactContentItem = contact,
            Contact = contact is null
                ? null
                : await BuildContactInformationAsync(contact),
            Activity = activityEditor,
            Subject = subjectEditor,
            ReturnUrl = GetSafeReturnUrl(returnUrl),
        };

        if (ModelState.IsValid)
        {
            // Disposition the activity through the source-neutral path so the configured subject flow runs.
            if (subject is not null)
            {
                activity.Subject = subject;
            }

            var result = await _activityDispositionService.ApplyAsync(new ActivityDispositionRequest
            {
                Activity = activity,
                DispositionId = activity.DispositionId,
                ActionScheduleDates = actionScheduleDates,
                ActionPreparationNotes = actionPreparationNotes,
                ActionsToCalendar = ToActionSet(actionAddToCalendar),
                Source = ActivityDispositionSource.Agent,
                ActorId = User.FindFirstValue(ClaimTypes.NameIdentifier),
                ActorDisplayName = await GetCurrentUserDisplayNameAsync(),
            });

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H["The activity has been completed successfully."]);

                if (!string.IsNullOrEmpty(model.ReturnUrl))
                {
                    return Redirect(model.ReturnUrl);
                }

                return RedirectToAction(nameof(Activities));
            }

            await _notifier.ErrorAsync(H["A disposition is required to complete this activity."]);
        }

        return View(model);
    }

    /// <summary>
    /// Builds the contact information card shown on the activity pages. The card shows who the contact is, so a
    /// list part on the contact type does not render the items listed under the contact there.
    /// </summary>
    private async Task<IShape> BuildContactInformationAsync(ContentItem contact)
    {
        var shape = await _contentItemDisplayManager.BuildDisplayAsync(contact, _updateModelAccessor.ModelUpdater, "Detail");

        RemoveListPartShapes(shape);

        return shape;
    }

    internal static void RemoveListPartShapes(IShape contactShape)
    {
        if (contactShape is not IZoneHolding zoneHolding ||
            zoneHolding.Zones["Content"] is not Shape content ||
            !content.HasItems)
        {
            return;
        }

        var listPartShapes = content.Items
            .OfType<IShape>()
            .Where(shape => shape.Metadata.Type == ContactListPartShapeTableProvider.ListPartName)
            .ToArray();

        foreach (var listPartShape in listPartShapes)
        {
            content.Remove(listPartShape.Metadata.Name);
        }
    }

    private string GetSafeReturnUrl(string returnUrl)
    {
        return !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : null;
    }

    /// <summary>
    /// Whether the activity has already reached an end state, so there is no outcome left to record.
    /// </summary>
    private static bool IsAlreadyFinished(OmnichannelActivity activity)
        => activity.Status is ActivityStatus.Completed or ActivityStatus.Cancelled or ActivityStatus.Purged;

    /// <summary>
    /// Tells the feature that offered the activity that the agent is still working on it, so the offer stays with them.
    /// Called by the Complete screen while it is open.
    /// </summary>
    /// <param name="id">The activity identifier.</param>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("omnichannel/activities/keep-alive/{id}")]
    public async Task<IActionResult> KeepAlive(string id)
    {
        var activity = await _omnichannelActivityManager.FindByIdAsync(id);

        if (activity is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.CompleteActivity, activity))
        {
            // The offer already ran out or went to someone else: the page says so instead of retrying.
            return Json(new { held = false });
        }

        var expiresUtc = await KeepOfferAliveAsync(activity);

        return Json(new { held = true, expiresUtc });
    }

    private async Task<DateTime?> KeepOfferAliveAsync(OmnichannelActivity activity)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        DateTime? expiresUtc = null;

        foreach (var keepAlive in HttpContext.RequestServices.GetServices<IActivityOfferKeepAlive>())
        {
            expiresUtc ??= await keepAlive.KeepAliveAsync(activity, userId, HttpContext.RequestAborted);
        }

        return expiresUtc;
    }

    /// <summary>
    /// Answers a refused completion. An agent who may complete their own activities and was refused this dialer record
    /// lost it rather than never having it: the offer ran out while they worked on it and the record went back to the
    /// queue. They are told so and sent back, instead of meeting a bare 403 that gave no reason and discarded their
    /// disposition. Anyone else, and any activity that is not dialer work, is still forbidden.
    /// </summary>
    private async Task<IActionResult> ForbidOrOwnershipLostAsync(OmnichannelActivity activity, string returnUrl)
    {
        if (string.IsNullOrEmpty(activity.DialerProfileId) ||
            !await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.CompleteOwnActivity))
        {
            return Forbid();
        }

        // The record was finished without the agent: the dialer dispositioned a call that was not answered, busy or not
        // in service, or gave up after the last attempt. It was not lost to another agent, so the agent is told it is
        // done, and nothing went wrong to warn about.
        if (activity.Status.IsTerminal())
        {
            return await AlreadyFinishedAsync(returnUrl);
        }

        HttpContext.RequestServices.GetService<ILogger<ActivitiesController>>()?.LogWarning(
            "User '{UserId}' could not complete dialer activity '{ActivityItemId}' because it is no longer reserved for them; its offer ran out or went to another agent.",
            User.FindFirstValue(ClaimTypes.NameIdentifier)?.SanitizeLogValue(),
            activity.ItemId.SanitizeLogValue());

        await _notifier.WarningAsync(H["This record is no longer reserved for you, so your disposition was not recorded. Its offer ran out and it went back to the queue for another agent."]);

        var safeReturnUrl = GetSafeReturnUrl(returnUrl);

        return string.IsNullOrEmpty(safeReturnUrl)
            ? RedirectToAction(nameof(Activities))
            : Redirect(safeReturnUrl);
    }

    /// <summary>
    /// Sends the agent back where they came from, told why the activity would not take their disposition.
    /// </summary>
    /// <remarks>
    /// This happens in ordinary use rather than only through a stale link: an automated call that hands off to a
    /// live agent concludes its own activity, so an agent who wraps up afterwards is dispositioning something the
    /// automation has already closed.
    /// </remarks>
    private async Task<IActionResult> AlreadyFinishedAsync(string returnUrl)
    {
        await _notifier.WarningAsync(H["This activity was already completed, so your disposition was not recorded."]);

        var safeReturnUrl = GetSafeReturnUrl(returnUrl);

        return string.IsNullOrEmpty(safeReturnUrl)
            ? RedirectToAction(nameof(Activities))
            : Redirect(safeReturnUrl);
    }

    /// <summary>
    /// Purges a scheduled activity from a contact profile.
    /// </summary>
    /// <param name="contentItemId">The contact content item identifier.</param>
    /// <param name="id">The activity identifier.</param>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("omnichannel/activities/purge/{contentItemId}/{id}")]
    public async Task<IActionResult> Purge(string contentItemId, string id)
    {
        var contact = await _contentManager.GetAsync(contentItemId, VersionOptions.Published);

        if (contact is null)
        {
            return NotFound();
        }

        var activity = await _omnichannelActivityManager.FindByIdAsync(id);

        if (!IsContactScheduledActivity(activity, contact.ContentItemId))
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.PurgeActivity, activity))
        {
            return Forbid();
        }

        var purgedAtUtc = _clock.UtcNow;
        var purgedById = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var purgedByUsername = User.Identity?.Name;

        ActivityPurgeHelper.Purge(
            activity,
            purgedAtUtc,
            purgedById,
            purgedByUsername);
        await _omnichannelActivityManager.UpdateAsync(activity);
        await _notifier.SuccessAsync(H["The activity has been purged successfully."]);

        return RedirectToAction(nameof(List), new { contentItemId = contact.ContentItemId });
    }

    /// <summary>
    /// Displays the bulk manage activities page.
    /// </summary>
    /// <param name="options">The filter options.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <param name="filterDisplayManager">The filter display manager.</param>
    /// <param name="bulkActionsDisplayManager">The bulk actions display manager.</param>
    [HttpGet]
    [Admin("omnichannel/manage-activities", "ManageOmnichannelActivities")]
    public async Task<IActionResult> ManageActivities(
        BulkManageActivityFilter options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory,
        [FromServices] IDisplayManager<BulkManageActivityFilter> filterDisplayManager,
        [FromServices] IDisplayManager<BulkManageOmnichannelActivityContainer> bulkActionsDisplayManager)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.ManageActivities))
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);

        options ??= new BulkManageActivityFilter();

        var header = await filterDisplayManager.UpdateEditorAsync(options, _updateModelAccessor.ModelUpdater, isNew: false);
        AddPagerRouteValues(options.RouteValues, pagerParameters);

        var result = await _omnichannelActivityManager.PageBulkManageableAsync(pager.Page, pager.PageSize, options);

        var pagerShape = await shapeFactory.PagerAsync(pager, result.Count, options.RouteValues);

        var contactsIds = result.Entries.Select(x => x.ContactContentItemId)
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct()
            .ToArray();

        var userIds = result.Entries.Select(x => x.AssignedToId)
            .Where(x => !string.IsNullOrEmpty(x))
            .Distinct()
            .ToArray();

        var contacts = await _contentManager.GetAsync(contactsIds, VersionOptions.Latest);

        var users = await _session.Query<User, UserIndex>(index => index.UserId.IsIn(userIds))
            .ListAsync();

        var entries = new List<OmnichannelActivityListEntry>();
        var contentTypeDefinitions = new Dictionary<string, ContentTypeDefinition>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in result.Entries)
        {
            var contact = contacts.FirstOrDefault(x => x.ContentItemId == entry.ContactContentItemId);

            var contentTypeDefinition = await GetSubjectContentTypeDefinitionAsync(entry, contentTypeDefinitions);

            var user = users.FirstOrDefault(x => x.UserId == entry.AssignedToId);

            // Each row carries the checkbox the bulk actions select it with.
            entries.Add(new OmnichannelActivityListEntry
            {
                Container = new OmnichannelActivityContainer(entry, contentTypeDefinition, contact, user),
                Selectable = true,
            });
        }

        var model = new BulkManageOmnichannelActivityContainer()
        {
            Header = header,

            // The admin-list tag builds a row per activity, in the layout (List or Grid) the site or the user picked.
            List = new AdminListContext<OmnichannelActivityListEntry>
            {
                Source = entries,
                Pager = pagerShape,
            },
            TotalCount = result.Count,
            CurrentPageSize = pager.PageSize,
        };

        dynamic bulkActionsShape = await bulkActionsDisplayManager.BuildDisplayAsync(model, _updateModelAccessor.ModelUpdater);
        model.BulkActions = bulkActionsShape.Content;

        return View(model);
    }

    private async Task<ContentTypeDefinition> GetSubjectContentTypeDefinitionAsync(
        OmnichannelActivity activity,
        Dictionary<string, ContentTypeDefinition> contentTypeDefinitions)
    {
        var subjectContentType = activity.SubjectContentType;

        if (string.IsNullOrEmpty(subjectContentType))
        {
            return new ContentTypeDefinition(nameof(OmnichannelActivity), activity.Kind.ToString());
        }

        if (!contentTypeDefinitions.TryGetValue(subjectContentType, out var contentTypeDefinition))
        {
            contentTypeDefinition = await _contentDefinitionManager.GetTypeDefinitionAsync(subjectContentType)
                ?? new ContentTypeDefinition(subjectContentType, subjectContentType);
            contentTypeDefinitions[subjectContentType] = contentTypeDefinition;
        }

        return contentTypeDefinition;
    }

    /// <summary>
    /// Processes a bulk action filter post for manage activities.
    /// </summary>
    /// <param name="filterDisplayManager">The filter display manager.</param>
    [HttpPost]
    [ActionName(nameof(ManageActivities))]
    [FormValueRequired("submit.Filter")]
    [Admin("omnichannel/manage-activities", "ManageOmnichannelActivities")]
    public async Task<ActionResult> ManageActivitiesFilterPost(
        PagerParameters pagerParameters,
        [FromServices] IDisplayManager<BulkManageActivityFilter> filterDisplayManager)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OmnichannelConstants.Permissions.ManageActivities))
        {
            return Forbid();
        }

        var options = new BulkManageActivityFilter();

        await filterDisplayManager.UpdateEditorAsync(options, _updateModelAccessor.ModelUpdater, isNew: false);
        AddPagerRouteValues(options.RouteValues, pagerParameters);

        return RedirectToAction(nameof(ManageActivities), options.RouteValues);
    }

    /// <summary>
    /// Processes a bulk action on selected activities.
    /// </summary>
    /// <param name="viewModel">The view model containing action and selection data.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="filterDisplayManager">The filter display manager.</param>
    /// <param name="activitySourceOptions">The activity sources registered by the enabled features.</param>
    [HttpPost]
    [ActionName(nameof(ManageActivities))]
    [FormValueRequired("submit.BulkAction")]
    [Admin("omnichannel/manage-activities", "ManageOmnichannelActivities")]
    public async Task<ActionResult> ManageActivitiesBulkActionPost(
        BulkManageActivitiesViewModel viewModel,
        PagerParameters pagerParameters,
        [FromServices] IDisplayManager<BulkManageActivityFilter> filterDisplayManager,
        [FromServices] ActivityBulkChangeService bulkChanges)
    {
        var requiredPermission = viewModel.BulkAction == BulkActivityAction.Purge
            ? OmnichannelConstants.Permissions.PurgeActivity
            : OmnichannelConstants.Permissions.ManageActivities;

        if (!await _authorizationService.AuthorizeAsync(User, requiredPermission))
        {
            return Forbid();
        }

        var filter = new BulkManageActivityFilter();
        await filterDisplayManager.UpdateEditorAsync(filter, _updateModelAccessor.ModelUpdater, isNew: false);
        AddPagerRouteValues(filter.RouteValues, pagerParameters);
        var applyToAllMatching = Request.Form["ApplyToAllMatching"]
            .Any(value => string.Equals(value, bool.TrueString, StringComparison.OrdinalIgnoreCase));

        if (viewModel.ItemIds is null || viewModel.ItemIds.Length == 0)
        {
            if (!applyToAllMatching)
            {
                await _notifier.WarningAsync(H["No activities were selected."]);

                return RedirectToAction(nameof(ManageActivities), filter.RouteValues);
            }
        }

        if (viewModel.BulkAction == BulkActivityAction.None)
        {
            await _notifier.WarningAsync(H["No action was selected."]);

            return RedirectToAction(nameof(ManageActivities), filter.RouteValues);
        }

        var activities = applyToAllMatching
            ? (await _omnichannelActivityManager.GetBulkManageableAsync(filter)).ToList()
            : await bulkChanges.LoadManageableAsync(viewModel.ItemIds, HttpContext.RequestAborted);

        var result = await bulkChanges.ApplyAsync(new ActivityBulkChangeRequest
        {
            Action = viewModel.BulkAction,
            Activities = activities,
            AssignToUserIds = viewModel.AssignToUserIds,
            ScheduledUtc = await ParseScheduledDateAsync(viewModel.NewScheduledDate),
            Instructions = viewModel.Instructions,
            UrgencyLevel = viewModel.NewUrgencyLevel,
            SubjectContentType = viewModel.NewSubjectContentType,
            NewSource = viewModel.NewSource,
            InteractionType = viewModel.NewInteractionType,
            ClearCurrentAssignment = viewModel.ClearCurrentAssignment,
            DialerProfileId = viewModel.NewDialerProfileId,
            CampaignId = viewModel.BulkAction == BulkActivityAction.ChangeDialerProfile
                ? viewModel.NewDialerCampaignId
                : viewModel.NewCampaignId,
            ActorId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            ActorUsername = User.Identity?.Name,
        }, HttpContext.RequestAborted);

        foreach (var warning in result.Warnings)
        {
            await _notifier.WarningAsync(H["{0}", warning.Value]);
        }

        if (result.Refusal is not null)
        {
            await _notifier.WarningAsync(H["{0}", result.Refusal.Value]);
        }
        else if (result.Processed > 0)
        {
            await _notifier.SuccessAsync(H["Successfully processed {0} activities.", result.Processed]);
        }
        else
        {
            await _notifier.WarningAsync(H["No activities were processed. Please verify the action parameters."]);
        }

        return RedirectToAction(nameof(ManageActivities), filter.RouteValues);
    }

    // The page's date box posts a date; it is the user's local midnight.
    private async Task<DateTime?> ParseScheduledDateAsync(string newScheduledDate)
    {
        if (string.IsNullOrEmpty(newScheduledDate))
        {
            return null;
        }

        if (!DateTime.TryParseExact(newScheduledDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var scheduledDate) &&
            !DateTime.TryParse(newScheduledDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out scheduledDate))
        {
            return null;
        }

        return await _localClock.ConvertToUtcAsync(scheduledDate);
    }

    private static void AddPagerRouteValues(RouteValueDictionary routeValues, PagerParameters pagerParameters)
    {
        if (pagerParameters.PageSize.HasValue)
        {
            routeValues["pageSize"] = pagerParameters.PageSize.Value.ToString(CultureInfo.InvariantCulture);
        }
    }

    // A page that shows two paged lists renders a page size selector under each, and both write the one
    // unprefixed "pageSize" query value, so the prefixed list takes its page number alone and shares the page size.
    private static PagerParameters WithSharedPageSize(PagerParameters prefixedPagerParameters, PagerParameters pagerParameters)
        => new()
        {
            Page = prefixedPagerParameters.Page,
            PageSize = pagerParameters.PageSize,
        };

    private static bool IsContactScheduledActivity(OmnichannelActivity activity, string contactContentItemId)
    {
        return activity is not null &&
            activity.Status == ActivityStatus.NotStated &&
            activity.InteractionType == ActivityInteractionType.Manual &&
            string.Equals(activity.ContactContentItemId, contactContentItemId, StringComparison.Ordinal);
    }

    private async Task<string> GetCurrentUserDisplayNameAsync()
    {
        var user = await _userManager.GetUserAsync(User);

        if (user is null)
        {
            return S["Unknown user"].Value;
        }

        var displayName = await _displayNameProvider.GetAsync(user, HttpContext.RequestAborted);

        return string.IsNullOrWhiteSpace(displayName) ? S["Unknown user"].Value : displayName;
    }

    // The ids of the follow-up actions whose box was ticked.
    private static HashSet<string> ToActionSet(Dictionary<string, bool> values)
    {
        return values is null
            ? []
            : values.Where(pair => pair.Value).Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal);
    }
}

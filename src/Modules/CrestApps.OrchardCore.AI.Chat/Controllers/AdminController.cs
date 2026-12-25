using System.Security.Claims;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Chat.Models;
using CrestApps.OrchardCore.AI.Chat.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;

using OrchardCore.DisplayManagement.Notify;

using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.AI.Chat.Controllers;

/// <summary>
/// Provides endpoints for managing admin resources.
/// </summary>
[Admin]
public sealed class AdminController : Controller
{
    private readonly IAIProfileManager _profileManager;
    private readonly IAIChatSessionManager _sessionManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IAIChatSessionAccessProvider> _sessionAccessProviders;
    private readonly IDisplayManager<AIChatSession> _sessionDisplayManager;
    private readonly IDisplayManager<AIChatSessionListOptions> _optionsDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IShapeFactory _shapeFactory;

    private readonly INotifier _notifier;
    private readonly ILogger _logger;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdminController"/> class.
    /// </summary>
    /// <param name="profileManager">The profile manager.</param>
    /// <param name="sessionManager">The session manager.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="sessionAccessProviders">The resource-specific system session access providers.</param>
    /// <param name="sessionDisplayManager">The session display manager.</param>
    /// <param name="optionsDisplayManager">The options display manager.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="htmlLocalizer">The html localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AdminController(
        IAIProfileManager profileManager,
        IAIChatSessionManager sessionManager,
        IAuthorizationService authorizationService,
        IEnumerable<IAIChatSessionAccessProvider> sessionAccessProviders,
        IDisplayManager<AIChatSession> sessionDisplayManager,
        IDisplayManager<AIChatSessionListOptions> optionsDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        IShapeFactory shapeFactory,
        INotifier notifier,
        ILogger<AdminController> logger,
        IHtmlLocalizer<AdminController> htmlLocalizer,
        IStringLocalizer<AdminController> stringLocalizer
        )
    {
        _profileManager = profileManager;
        _sessionManager = sessionManager;
        _authorizationService = authorizationService;
        _sessionAccessProviders = sessionAccessProviders;
        _sessionDisplayManager = sessionDisplayManager;
        _optionsDisplayManager = optionsDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _shapeFactory = shapeFactory;
        _notifier = notifier;
        _logger = logger;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Performs the index operation.
    /// </summary>
    /// <param name="profileId">The profile id.</param>
    /// <param name="sessionId">The session id.</param>
    /// <param name="resourceId">The external resource that owns a system session.</param>
    /// <param name="pagerOptions">The pager options.</param>
    [Admin("ai/chat/session/{profileId}/{sessionId?}", "AIChatSessionsIndex")]
    public async Task<IActionResult> Index(
        string profileId,
        string sessionId,
        string resourceId,
        [FromServices] IOptions<PagerOptions> pagerOptions)
    {
        var profile = await _profileManager.FindByIdAsync(profileId);

        if (profile is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, AIPermissions.QueryAnyAIProfile, profile))
        {
            return Forbid();
        }

        var model = new ChatSessionViewModel
        {
            ProfileId = profile.ItemId,
            History = []
        };

        var userId = CurrentUserId();

        if (!string.IsNullOrEmpty(sessionId))
        {
            // Load the session unscoped: system-owned sessions (for example an automated AI voice or SMS
            // conversation) carry no UserId, so the user-scoped FindAsync would never return them and the
            // "Review AI conversation" link would 404. Ownership is enforced by the checks below instead —
            // a user session belonging to someone else is rejected, and a system session must pass the
            // resource-based access providers.
            var chatSession = await _sessionManager.FindByIdAsync(sessionId);

            if (chatSession == null || chatSession.ProfileId != profile.ItemId)
            {
                _logger.LogWarning(
                    "AI chat session page: session {SessionId} was not found for profile {ProfileId} (stored profile {StoredProfileId}, resource {ResourceId}).",
                    sessionId.SanitizeLogValue(),
                    profile.ItemId,
                    chatSession?.ProfileId,
                    resourceId.SanitizeLogValue());

                return NotFound();
            }

            if (!string.IsNullOrEmpty(chatSession.UserId) && chatSession.UserId != userId)
            {
                _logger.LogWarning(
                    "AI chat session page: user {UserId} was refused session {SessionId} of profile {ProfileId} because it belongs to another user.",
                    userId,
                    sessionId.SanitizeLogValue(),
                    profile.ItemId);

                return Forbid();
            }

            if (string.IsNullOrEmpty(chatSession.UserId))
            {
                if (!await CanAccessSystemSessionAsync(profile.ItemId, sessionId, resourceId))
                {
                    _logger.LogWarning(
                        "AI chat session page: user {UserId} was refused system-owned session {SessionId} of profile {ProfileId}; no access provider authorized resource {ResourceId}.",
                        userId,
                        sessionId.SanitizeLogValue(),
                        profile.ItemId,
                        resourceId.SanitizeLogValue());

                    return Forbid();
                }

                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    _logger.LogDebug(
                        "AI chat session page: user {UserId} is reviewing system-owned session {SessionId} of profile {ProfileId} through resource {ResourceId}; the transcript is rendered read-only and the chat hub is not asked to load it.",
                        userId,
                        sessionId.SanitizeLogValue(),
                        profile.ItemId,
                        resourceId.SanitizeLogValue());
                }
            }

            model.SessionId = sessionId;
            model.Content = await _sessionDisplayManager.BuildEditorAsync(chatSession, _updateModelAccessor.ModelUpdater, isNew: false);
        }
        else
        {
            var chatSession = new AIChatSession
            {
                ProfileId = profileId,
                UserId = userId,
            };

            model.Content = await _sessionDisplayManager.BuildEditorAsync(chatSession, _updateModelAccessor.ModelUpdater, isNew: true);
        }

        var sessionResult = await _sessionManager.PageAsync(1, pagerOptions.Value.GetPageSize(), new AIChatSessionQueryContext
        {
            ProfileId = profileId,
        });

        foreach (var entry in sessionResult.Sessions)
        {
            var summary = await _shapeFactory.CreateAsync("AIChatSessionListItem");
            summary.Properties["Entry"] = entry;

            model.History.Add(summary);
        }

        return View(model);
    }

    private async Task<bool> CanAccessSystemSessionAsync(
        string profileId,
        string sessionId,
        string resourceId)
    {
        foreach (var provider in _sessionAccessProviders)
        {
            if (await provider.CanAccessAsync(User, profileId, sessionId, resourceId))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Performs the history operation.
    /// </summary>
    /// <param name="profileId">The profile id.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="options">The options.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    [Admin("ai/chat/history/{profileId}", "AIChatHistory")]
    public async Task<IActionResult> History(
        string profileId,
        PagerParameters pagerParameters,
        AIChatSessionListOptions options,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        var profile = await _profileManager.FindByIdAsync(profileId);

        if (profile is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, AIPermissions.QueryAnyAIProfile, profile))
        {
            return Forbid();
        }

        if (!string.IsNullOrWhiteSpace(options.SearchText))
        {
            // Populate route values to maintain previous route data when generating page links.

            options.RouteValues.TryAdd("q", options.SearchText);
        }

        // The pager resolves the page size the viewer chose, so the query reads exactly the page the pager shows.
        var pager = new Pager(pagerParameters, pagerOptions.Value);

        var sessionResult = await _sessionManager.PageAsync(pager.Page, pager.PageSize, new AIChatSessionQueryContext
        {
            ProfileId = profileId,
            Name = options.SearchText
        });

        var itemsPerPage = pagerOptions.Value.MaxPagedCount > 0
            ? pagerOptions.Value.MaxPagedCount
            : sessionResult.Count;

        var pagerShape = await shapeFactory.PagerAsync(pager, itemsPerPage, options.RouteValues);
        var sessions = sessionResult.Sessions.ToList();

        var shapeViewModel = await shapeFactory.CreateAsync<ListChatSessionsViewModel>("AIChatSessionsList", async viewModel =>
        {
            viewModel.ProfileId = profileId;
            viewModel.ChatSessions = sessions;
            viewModel.Pager = pagerShape;
            viewModel.Options = options;

            // The admin-list tag builds a row per session, in the layout (List or Grid) the site or the user picked.
            viewModel.List = new AdminListContext<AIChatSessionEntry>
            {
                Source = sessions,
                Pager = pagerShape,
            };

            viewModel.Header = await _optionsDisplayManager.BuildEditorAsync(options, _updateModelAccessor.ModelUpdater, false);
        });

        return View(shapeViewModel);
    }

    /// <summary>
    /// Performs the history post operation.
    /// </summary>
    /// <param name="profileId">The profile id.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    [HttpPost]
    [ActionName(nameof(History))]
    public async Task<ActionResult> HistoryPost(string profileId, PagerParameters pagerParameters)
    {
        var profile = await _profileManager.FindByIdAsync(profileId);

        if (profile is null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, AIPermissions.QueryAnyAIProfile, profile))
        {
            return Forbid();
        }

        var options = new AIChatSessionListOptions();

        // Evaluate the values provided in the form post and map them to the filter result and route values.
        await _optionsDisplayManager.UpdateEditorAsync(options, _updateModelAccessor.ModelUpdater, false);

        // The route value must always be added after the editors have updated the models.

        options.RouteValues.TryAdd("q", options.SearchText);
        options.RouteValues.TryAdd("profileId", profileId);
        options.RouteValues.TryAdd("pageSize", pagerParameters.PageSize);

        return RedirectToAction(nameof(History), options.RouteValues);
    }

    [Admin("ai/chat/interact/{profileId}/", "AIChatNewSession")]

    /// <summary>
    /// Performs the chat operation.
    /// </summary>
    /// <param name="profileId">The profile id.</param>
    public IActionResult Chat(string profileId)
        => RedirectToAction(nameof(Index), new { profileId });

    /// <summary>
    /// Performs the test operation.
    /// </summary>
    /// <param name="profileId">The profile id.</param>
    /// <param name="imagePolicy">The image policy the page sends when the site turns it on.</param>
    [Admin("ai/chat/test/{profileId}", "AIChatTestProfile")]
    public async Task<IActionResult> Test(string profileId, [FromServices] ChatImageContentSecurityPolicy imagePolicy)
    {
        var profile = await _profileManager.FindByIdAsync(profileId);

        if (profile is null)
        {
            return NotFound();
        }

        if (profile.Type != AIProfileType.Utility && profile.Type != AIProfileType.Agent)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, AIPermissions.QueryAnyAIProfile, profile))
        {
            return Forbid();
        }

        var model = new TestProfileViewModel
        {
            ProfileId = profileId,
            Profile = profile,
        };

        // The page renders the profile's answers as Markdown in a view of its own, not in a chat shape.
        imagePolicy.Apply(HttpContext);

        return View(model);
    }

    /// <summary>
    /// Removes the .
    /// </summary>
    /// <param name="sessionId">The session id.</param>
    [HttpPost]
    [Admin("ai/chat/chat-session/delete/{sessionId}", "DeleteChatSession")]
    public async Task<IActionResult> Delete(string sessionId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AIPermissions.DeleteChatSession))
        {
            return Forbid();
        }

        var chatSession = await _sessionManager.FindAsync(sessionId);

        if (chatSession == null)
        {
            return NotFound();
        }

        var profile = await _profileManager.FindByIdAsync(chatSession.ProfileId);

        if (profile == null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, AIPermissions.QueryAnyAIProfile, profile))
        {
            return Forbid();
        }

        if (await _sessionManager.DeleteAsync(sessionId))
        {
            await _notifier.SuccessAsync(H["Chat session has been deleted successfully."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["Unable to delete the chat session."]);
        }

        return RedirectToAction(nameof(History), new { profileId = chatSession.ProfileId });
    }

    /// <summary>
    /// Removes the all.
    /// </summary>
    /// <param name="profileId">The profile id.</param>
    [HttpPost]
    [Admin("ai/chat/history/{profileId}/delete-all", "DeleteAllChatSessions")]
    public async Task<IActionResult> DeleteAll(string profileId)
    {
        if (!await _authorizationService.AuthorizeAsync(User, AIPermissions.DeleteAllChatSessions))
        {
            return Forbid();
        }

        var profile = await _profileManager.FindByIdAsync(profileId);

        if (profile == null)
        {
            return NotFound();
        }

        if (!await _authorizationService.AuthorizeAsync(User, AIPermissions.QueryAnyAIProfile, profile))
        {
            return Forbid();
        }

        var count = await _sessionManager.DeleteAllAsync(profileId);

        if (count > 0)
        {
            await _notifier.SuccessAsync(H["All chat sessions have been deleted successfully."]);
        }
        else
        {
            await _notifier.InformationAsync(H["No chat sessions found to delete."]);
        }

        return RedirectToAction(nameof(Index), new { profileId });
    }

    private string CurrentUserId()
        => User.FindFirstValue(ClaimTypes.NameIdentifier);
}

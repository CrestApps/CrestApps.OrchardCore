using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Drivers;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.AI.Suggestions.ViewModels;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Locking.Distributed;
using OrchardCore.Navigation;
using OrchardCore.RateLimits;
using OrchardCore.Routing;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.AI.Suggestions.Controllers;

/// <summary>
/// The suggestions list, a suggestion's page, and asking for, accepting, rejecting and undoing suggestions.
/// </summary>
[Admin]
public sealed class AISuggestionsController : Controller
{
    private readonly IAISuggestionService _suggestions;
    private readonly AISuggestionStore _store;
    private readonly AISuggestionAccess _access;
    private readonly IEnumerable<IAISuggestionKind> _kinds;
    private readonly UserManager<IUser> _userManager;
    private readonly INotifier _notifier;
    private readonly IDistributedLock _locks;
    private readonly global::YesSql.ISession _session;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(60);

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionsController"/> class.
    /// </summary>
    public AISuggestionsController(
        IAISuggestionService suggestions,
        AISuggestionStore store,
        AISuggestionAccess access,
        IEnumerable<IAISuggestionKind> kinds,
        UserManager<IUser> userManager,
        INotifier notifier,
        IDistributedLock locks,
        global::YesSql.ISession session,
        IHtmlLocalizer<AISuggestionsController> htmlLocalizer,
        IStringLocalizer<AISuggestionsController> stringLocalizer)
    {
        _suggestions = suggestions;
        _store = store;
        _access = access;
        _kinds = kinds;
        _userManager = userManager;
        _notifier = notifier;
        _locks = locks;
        _session = session;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the suggestions the user may see: their own, or everyone's.
    /// </summary>
    [Admin("ai/suggestions", "AISuggestionsIndex")]
    public async Task<IActionResult> Index(AISuggestionListOptions options, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (await _access.GetScopeAsync(User) is not { } scope)
        {
            return Forbid();
        }

        options ??= new AISuggestionListOptions();

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (suggestions, count) = await _store.PageAsync(scope, new AISuggestionQuery
        {
            Kind = options.Kind,
            Status = options.Status,
            Skip = pager.GetStartIndex(),
            Take = pager.PageSize,
        }, HttpContext.RequestAborted);

        options.Kinds =
        [
            new SelectListItem(S["Any kind"], string.Empty, string.IsNullOrEmpty(options.Kind)),
            .. _kinds.OrderBy(kind => kind.DisplayName.ToString(), StringComparer.CurrentCultureIgnoreCase)
                .Select(kind => new SelectListItem(kind.DisplayName.ToString(), kind.Name, kind.Name == options.Kind)),
        ];
        options.Statuses =
        [
            new SelectListItem(S["Any state"], string.Empty, options.Status is null),
            .. Enum.GetValues<AISuggestionStatus>().Select(status => new SelectListItem(AISuggestionNames.Status(S, status), status.ToString(), options.Status == status)),
        ];

        var routeData = new RouteData();

        if (!string.IsNullOrEmpty(options.Kind))
        {
            routeData.Values["Options.Kind"] = options.Kind;
        }

        if (options.Status is { } chosen)
        {
            routeData.Values["Options.Status"] = chosen.ToString();
        }

        var filters = await shapeFactory.CreateAdminListFiltersAsync(
            "AISuggestions",
            "ai-suggestions-form",
            new AdminListFilter("Options.Kind", options.Kinds, S["Filter by kind"], S["Kind"]),
            new AdminListFilter("Options.Status", options.Statuses, S["Filter by state"], S["State"]));

        return View(new AISuggestionListViewModel
        {
            Options = options,
            List = new AdminListContext<AISuggestion>
            {
                Source = suggestions,
                ToolbarActions = filters,
                Pager = await shapeFactory.PagerAsync(pager, count, routeData),
            },
        });
    }

    /// <summary>
    /// Keeps the filters in the address when the list's form is submitted.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("ai/suggestions", "AISuggestionsIndex")]
    public IActionResult IndexFilterPost(AISuggestionListOptions options)
        => RedirectToAction(nameof(Index), new RouteValueDictionary
        {
            ["Options.Kind"] = options?.Kind,
            ["Options.Status"] = options?.Status?.ToString(),
        });

    /// <summary>
    /// Shows a suggestion, with what the model answered and the buttons to decide it.
    /// </summary>
    /// <param name="id">The suggestion.</param>
    [Admin("ai/suggestions/{id}", "AISuggestionsDisplay")]
    public async Task<IActionResult> Display(string id)
    {
        if (await _suggestions.FindAsync(id, HttpContext.RequestAborted) is not { } suggestion)
        {
            return NotFound();
        }

        if (!await _access.CanViewAsync(User, suggestion))
        {
            return Forbid();
        }

        var kind = KindOf(suggestion.Kind);
        var canDecide = await _access.CanDecideAsync(User, suggestion);
        var route = kind?.GetSubjectRoute(suggestion.Subject);

        return View(new AISuggestionViewModel
        {
            Suggestion = suggestion,
            KindName = kind?.DisplayName.ToString() ?? suggestion.Kind,
            SubjectUrl = route is null ? null : Url.RouteUrl(new RouteValueDictionary(route)),
            UserName = await NameOfAsync(suggestion.UserId),
            DecidedByName = await NameOfAsync(suggestion.DecidedByUserId),
            CanDecide = canDecide && kind is not null && suggestion.Status == AISuggestionStatus.Pending,
            CanUndo = canDecide && kind is not null && suggestion.Status is AISuggestionStatus.AutoApplied or AISuggestionStatus.Accepted,
            Editable = suggestion.Result is null || suggestion.Result.Count == 0,
            Fields = AISuggestionNames.Fields(suggestion.Result),
        });
    }

    /// <summary>
    /// Asks the kind for a suggestion about a record, as the user, and opens it.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="id">The record.</param>
    /// <param name="values">Extra values the kind reads, such as a day.</param>
    [HttpPost]
    [Admin("ai/suggestions/suggest", "AISuggestionsSuggest")]
    [RateLimitGroup(RateLimitsStartup.SuggestGroup)]
    public async Task<IActionResult> Suggest(string kind, string id, Dictionary<string, string> values)
    {
        if (KindOf(kind) is not { } suggestionKind || string.IsNullOrEmpty(id))
        {
            return NotFound();
        }

        if (!await _access.CanRequestAsync(User))
        {
            return Forbid();
        }

        var context = new AISuggestionContext { SubjectId = id, User = User };

        foreach (var value in values ?? [])
        {
            if (!string.IsNullOrWhiteSpace(value.Value))
            {
                context.Values[value.Key] = value.Value.Trim();
            }
        }

        var result = await suggestionKind.SuggestAsync(context, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            await _notifier.ErrorAsync(H["{0}", result.Error]);

            var route = suggestionKind.GetSubjectRoute(new global::CrestApps.OrchardCore.Records.RecordRef(suggestionKind.SubjectKind, id));

            return route is null ? RedirectToAction(nameof(Index)) : RedirectToRoute(new RouteValueDictionary(route));
        }

        return RedirectToAction(nameof(Display), new { id = result.Suggestion.ItemId });
    }

    /// <summary>
    /// Accepts a suggestion: the kind applies it as the user (a draft, never sent or published).
    /// </summary>
    /// <param name="id">The suggestion.</param>
    /// <param name="text">The text as the user changed it.</param>
    [HttpPost]
    [Admin("ai/suggestions/{id}/accept", "AISuggestionsAccept")]
    public async Task<IActionResult> Accept(string id, string text)
    {
        if (await FindDecidableAsync(id) is not { } found)
        {
            return Forbid();
        }

        // Applied once: under the suggestion's lock, on the stored suggestion, only while it may still be accepted, and
        // saved before the lock is let go, so a second click finds it accepted.
        return await DecideLockedAsync(found.Suggestion, AISuggestionStatus.Accepted, async suggestion =>
        {
            var kind = found.Kind;
            var applied = await kind.AcceptAsync(suggestion, User, string.IsNullOrWhiteSpace(text) ? null : text.Trim(), HttpContext.RequestAborted);

            if (!applied.Succeeded)
            {
                await _notifier.ErrorAsync(H["{0}", applied.Error]);

                return null;
            }

            var result = suggestion.Result;

            if (applied.Result is not null)
            {
                result = suggestion.Result?.DeepClone() as JsonObject ?? [];
                result["applied"] = applied.Result.DeepClone();
            }

            var decided = await _suggestions.DecideAsync(id, new AISuggestionDecision
            {
                Status = AISuggestionStatus.Accepted,
                UserId = AISuggestionUsers.IdOf(User),
                Result = result,
                Note = string.IsNullOrWhiteSpace(text) || text.Trim() == suggestion.Text ? null : S["Changed before it was accepted."],
            }, HttpContext.RequestAborted);

            if (!decided.Succeeded)
            {
                await _notifier.ErrorAsync(H["{0}", decided.Error]);

                return null;
            }

            await _notifier.SuccessAsync(H["The suggestion was accepted."]);

            if (!string.IsNullOrEmpty(applied.Warning))
            {
                await _notifier.WarningAsync(H["{0}", applied.Warning]);
            }

            return applied.Route is null
                ? RedirectToAction(nameof(Display), new { id })
                : RedirectToRoute(new RouteValueDictionary(applied.Route));
        });
    }

    /// <summary>
    /// Rejects a suggestion.
    /// </summary>
    /// <param name="id">The suggestion.</param>
    /// <param name="note">Why.</param>
    [HttpPost]
    [Admin("ai/suggestions/{id}/reject", "AISuggestionsReject")]
    public async Task<IActionResult> Reject(string id, string note)
    {
        if (await FindDecidableAsync(id) is null)
        {
            return Forbid();
        }

        var result = await _suggestions.DecideAsync(id, new AISuggestionDecision
        {
            Status = AISuggestionStatus.Rejected,
            UserId = AISuggestionUsers.IdOf(User),
            Note = note,
        }, HttpContext.RequestAborted);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The suggestion was rejected."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["{0}", result.Error]);
        }

        return RedirectToAction(nameof(Display), new { id });
    }

    /// <summary>
    /// Undoes what an applied or accepted suggestion changed.
    /// </summary>
    /// <param name="id">The suggestion.</param>
    [HttpPost]
    [Admin("ai/suggestions/{id}/undo", "AISuggestionsUndo")]
    public async Task<IActionResult> Undo(string id)
    {
        if (await FindDecidableAsync(id) is not { } found)
        {
            return Forbid();
        }

        // Undone once, as Accept applies once.
        return await DecideLockedAsync(found.Suggestion, AISuggestionStatus.Undone, async suggestion =>
        {
            if (await found.Kind.UndoAsync(suggestion, User, HttpContext.RequestAborted) is { } error)
            {
                await _notifier.ErrorAsync(H["{0}", error]);

                return null;
            }

            var decided = await _suggestions.DecideAsync(id, new AISuggestionDecision
            {
                Status = AISuggestionStatus.Undone,
                UserId = AISuggestionUsers.IdOf(User),
            }, HttpContext.RequestAborted);

            if (!decided.Succeeded)
            {
                await _notifier.ErrorAsync(H["{0}", decided.Error]);

                return null;
            }

            await _notifier.SuccessAsync(H["What the suggestion changed was put back."]);

            return RedirectToAction(nameof(Display), new { id });
        });
    }

    // Runs a decision under the suggestion's lock: the suggestion is read again from the database, the move is checked
    // on it before anything is applied, and the work is saved inside the lock. Work that returns null failed: nothing is
    // saved, and the suggestion's page opens again.
    private async Task<IActionResult> DecideLockedAsync(AISuggestion loaded, AISuggestionStatus target, Func<AISuggestion, Task<IActionResult>> work)
    {
        var id = loaded.ItemId;
        var (locker, locked) = await _locks.TryAcquireLockAsync(LockKey(id), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            await _notifier.WarningAsync(H["Someone else is deciding this suggestion. Try again in a moment."]);

            return RedirectToAction(nameof(Display), new { id });
        }

        await using (locker)
        {
            _session.Detach(loaded, AISuggestionsConstants.CollectionName);

            if (await _suggestions.FindAsync(id, HttpContext.RequestAborted) is not { } suggestion)
            {
                return NotFound();
            }

            if (!DefaultAISuggestionService.CanMove(suggestion.Status, target))
            {
                await _notifier.WarningAsync(H["The suggestion was already decided."]);

                return RedirectToAction(nameof(Display), new { id });
            }

            var result = await work(suggestion);

            if (result is null)
            {
                await _session.CancelAsync();

                return RedirectToAction(nameof(Display), new { id });
            }

            await _session.SaveChangesAsync(HttpContext.RequestAborted);

            return result;
        }
    }

    private static string LockKey(string suggestionId)
        => "AI_SUGGESTION_" + suggestionId;

    private IAISuggestionKind KindOf(string name)
        => string.IsNullOrEmpty(name) ? null : _kinds.FirstOrDefault(kind => string.Equals(kind.Name, name, StringComparison.Ordinal));

    private async Task<(AISuggestion Suggestion, IAISuggestionKind Kind)?> FindDecidableAsync(string id)
    {
        if (await _suggestions.FindAsync(id, HttpContext.RequestAborted) is not { } suggestion
            || KindOf(suggestion.Kind) is not { } kind
            || !await _access.CanDecideAsync(User, suggestion))
        {
            return null;
        }

        return (suggestion, kind);
    }

    private async Task<string> NameOfAsync(string userId)
        => string.IsNullOrEmpty(userId) ? null : (await _userManager.FindByIdAsync(userId))?.UserName ?? userId;
}

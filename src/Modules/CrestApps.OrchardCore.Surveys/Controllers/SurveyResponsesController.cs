using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Surveys.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Surveys.Controllers;

/// <summary>
/// The responses of a survey for staff: the list, one response, voiding and deleting, and the preview of a survey.
/// </summary>
[Admin]
public sealed class SurveyResponsesController : Controller
{
    private const string VoidAction = "Void";
    private const string DeleteAction = "Delete";

    private readonly SurveyStore _surveyStore;
    private readonly SurveyResponseStore _responseStore;
    private readonly SurveyCollectorStore _collectorStore;
    private readonly SurveyResponseList _list;
    private readonly ISurveyVersionCache _versionCache;
    private readonly SurveyRuntimeVersions _versions;
    private readonly ISurveyResponseService _responses;
    private readonly SurveyRunnerShapes _shapes;
    private readonly SurveyRespondentIdentityFactory _identities;
    private readonly IDisplayManager<SurveyResponse> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly ISurveyAuthorizationService _surveyAuthorization;
    private readonly IShapeFactory _shapeFactory;
    private readonly INotifier _notifier;
    private readonly IServiceProvider _serviceProvider;
    private readonly IStringLocalizer S;
    private readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyResponsesController"/> class.
    /// </summary>
    /// <param name="surveyStore">The survey store.</param>
    /// <param name="responseStore">The response store.</param>
    /// <param name="collectorStore">The collector store.</param>
    /// <param name="list">The responses list, its small-group rule and who may remove a response.</param>
    /// <param name="versionCache">The version cache.</param>
    /// <param name="versions">The runtime versions.</param>
    /// <param name="responses">The response service.</param>
    /// <param name="shapes">The runner shapes.</param>
    /// <param name="identities">The respondent identity factory.</param>
    /// <param name="displayManager">The display manager of responses.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="surveyAuthorization">The survey authorization service.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="serviceProvider">The services.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public SurveyResponsesController(
        SurveyStore surveyStore,
        SurveyResponseStore responseStore,
        SurveyCollectorStore collectorStore,
        SurveyResponseList list,
        ISurveyVersionCache versionCache,
        SurveyRuntimeVersions versions,
        ISurveyResponseService responses,
        SurveyRunnerShapes shapes,
        SurveyRespondentIdentityFactory identities,
        IDisplayManager<SurveyResponse> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        ISurveyAuthorizationService surveyAuthorization,
        IShapeFactory shapeFactory,
        INotifier notifier,
        IServiceProvider serviceProvider,
        IStringLocalizer<SurveyResponsesController> stringLocalizer,
        IHtmlLocalizer<SurveyResponsesController> htmlLocalizer)
    {
        _surveyStore = surveyStore;
        _responseStore = responseStore;
        _collectorStore = collectorStore;
        _list = list;
        _versionCache = versionCache;
        _versions = versions;
        _responses = responses;
        _shapes = shapes;
        _identities = identities;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _surveyAuthorization = surveyAuthorization;
        _shapeFactory = shapeFactory;
        _notifier = notifier;
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Lists the responses of a survey.
    /// </summary>
    /// <param name="id">The survey.</param>
    /// <param name="options">The filters.</param>
    /// <param name="pagerParameters">The pager.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <returns>The page.</returns>
    [Admin("surveys/{id}/responses", "SurveysResponses")]
    public async Task<IActionResult> Index(string id, SurveyResponsesIndexViewModel options, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions)
    {
        var survey = await _surveyStore.FindByIdAsync(id);

        if (survey is null)
        {
            return NotFound();
        }

        if (!await AuthorizeAsync(survey, SurveyOperation.ViewResponses))
        {
            return Forbid();
        }

        options ??= new SurveyResponsesIndexViewModel();
        options.Survey = survey;

        var pager = new Pager(pagerParameters, pagerOptions.Value);

        // The filters, the small-group rule of an anonymous survey, the label search and the order are the shared
        // SurveyResponseList's, which the API and the AI tools list through too.
        var page = await _list.ListAsync(survey, new SurveyResponseListFilter
        {
            Status = options.Status,
            Version = options.Version,
            CollectorId = options.Collector,
            IncludeTest = options.IncludeTest,
            Search = options.Search,
            UpkeepStopped = options.UpkeepStopped,
        }, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        IEnumerable<SurveyResponse> items = page.Items;
        var count = page.Count;

        options.HiddenBelow = page.HiddenBelow;
        options.HidesSmallStatusGroups = page.HidesSmallStatusGroups;

        options.UpkeepStoppedCount = await _list.CountUpkeepStoppedAsync(survey.ItemId, HttpContext.RequestAborted);
        // The permission is checked first, so it never depends on the stuck count.
        var canRetryUpkeep = await AuthorizeAsync(survey, SurveyOperation.RetryUpkeep);
        options.CanRetryUpkeep = canRetryUpkeep && options.UpkeepStoppedCount > 0;

        options.StatusOptions =
        [
            new SelectListItem(S["All statuses"], string.Empty, string.IsNullOrEmpty(options.Status)),
            new SelectListItem(S["In progress"], nameof(SurveyResponseStatus.InProgress), options.Status == nameof(SurveyResponseStatus.InProgress)),
            new SelectListItem(S["Completed"], nameof(SurveyResponseStatus.Completed), options.Status == nameof(SurveyResponseStatus.Completed)),
            new SelectListItem(S["Screened out"], nameof(SurveyResponseStatus.ScreenedOut), options.Status == nameof(SurveyResponseStatus.ScreenedOut)),
            new SelectListItem(S["Abandoned"], nameof(SurveyResponseStatus.Abandoned), options.Status == nameof(SurveyResponseStatus.Abandoned)),
            new SelectListItem(S["Voided"], nameof(SurveyResponseStatus.Voided), options.Status == nameof(SurveyResponseStatus.Voided)),
        ];

        options.VersionOptions = [new SelectListItem(S["All versions"], string.Empty, string.IsNullOrEmpty(options.Version))];

        // The version numbers come from the version index: the filter never loads the versions' definitions.
        foreach (var published in await _serviceProvider.GetRequiredService<SurveyVersionStore>().ListNumbersAsync(survey.ItemId, HttpContext.RequestAborted))
        {
            var number = published.ToString(System.Globalization.CultureInfo.InvariantCulture);
            options.VersionOptions.Add(new SelectListItem(S["Version {0}", published], number, options.Version == number));
        }

        options.CollectorOptions = [new SelectListItem(S["All collectors"], string.Empty, string.IsNullOrEmpty(options.Collector))];

        foreach (var collector in await _collectorStore.ListBySurveyAsync(survey.ItemId))
        {
            options.CollectorOptions.Add(new SelectListItem(collector.Name, collector.ItemId, options.Collector == collector.ItemId));
        }

        if (await AuthorizeAsync(survey, SurveyOperation.DeleteResponses))
        {
            options.BulkActions =
            [
                new SelectListItem(S["Void"], VoidAction),
                new SelectListItem(S["Delete"], DeleteAction),
            ];

            // Each row offers Void and Delete only when the user may remove that response.
            var rowActions = _serviceProvider.GetRequiredService<SurveyResponseRowActions>();

            foreach (var item in items)
            {
                if (await MayRemoveAsync(survey, item))
                {
                    rowActions.RemovableIds.Add(item.ItemId);
                }
            }
        }

        var routeData = new RouteData();
        routeData.Values[nameof(options.Status)] = options.Status;
        routeData.Values[nameof(options.Version)] = options.Version;
        routeData.Values[nameof(options.Collector)] = options.Collector;
        routeData.Values[nameof(options.IncludeTest)] = options.IncludeTest;
        routeData.Values[nameof(options.Search)] = options.Search;
        routeData.Values[nameof(options.UpkeepStopped)] = options.UpkeepStopped;

        options.List = new AdminListContext<SurveyResponse>
        {
            Source = items,
            Pager = (IShape)await _shapeFactory.PagerAsync(pager, count, routeData),
        };

        return View(options);
    }

    /// <summary>
    /// Applies a bulk action to responses.
    /// </summary>
    /// <param name="id">The survey.</param>
    /// <param name="options">The filters and the bulk action.</param>
    /// <param name="itemIds">The responses.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.BulkAction")]
    [Admin("surveys/{id}/responses", "SurveysResponses")]
    public async Task<IActionResult> IndexBulk(string id, SurveyResponsesIndexViewModel options, IEnumerable<string> itemIds)
    {
        var survey = await _surveyStore.FindByIdAsync(id);

        if (survey is null)
        {
            return NotFound();
        }

        if (!await AuthorizeAsync(survey, SurveyOperation.DeleteResponses))
        {
            return Forbid();
        }

        var kind = options?.BulkAction switch
        {
            VoidAction => SurveyResponseRemovalKind.Void,
            DeleteAction => SurveyResponseRemovalKind.Delete,
            _ => (SurveyResponseRemovalKind?)null,
        };

        // Nobody voids or deletes their own response, which would give a failed attempt back; a given grade changes only
        // for whoever may change scores (SurveyResponseList.MayRemoveAsync).
        var result = await _list.RemoveAsync(User, survey, itemIds, kind, S["Voided from the responses list."], HttpContext.RequestAborted);
        var done = result.Done.Count;
        var refused = result.Refused.Count;
        var busy = result.Busy;

        // The notice counts only the responses that changed, and says how many were left alone and why.
        await _notifier.SuccessAsync(H["{0} responses were changed.", done]);

        if (refused > 0)
        {
            await _notifier.WarningAsync(H["{0} responses were left as they were: they are your own, or they carry a grade you aren't allowed to change.", refused]);
        }

        if (busy)
        {
            await _notifier.WarningAsync(H["Some responses were being changed and were left as they were. Try again."]);
        }

        return RedirectToAction(nameof(Index), new { id });
    }

    /// <summary>
    /// Filters the list.
    /// </summary>
    /// <param name="id">The survey.</param>
    /// <param name="options">The filters.</param>
    /// <returns>A redirect to the filtered list.</returns>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("surveys/{id}/responses", "SurveysResponses")]
    public IActionResult IndexFilter(string id, SurveyResponsesIndexViewModel options)
        => RedirectToAction(nameof(Index), new
        {
            id,
            options?.Status,
            options?.Version,
            options?.Collector,
            options?.IncludeTest,
            options?.Search,
            options?.UpkeepStopped,
        });

    /// <summary>
    /// Shows one response with every detail.
    /// </summary>
    /// <param name="id">The response.</param>
    /// <returns>The page.</returns>
    [Admin("surveys/responses/{id}", "SurveysResponse")]
    public async Task<IActionResult> Details(string id)
    {
        var response = await _responseStore.FindByIdAsync(id);
        var survey = response is null ? null : await _surveyStore.FindByIdAsync(response.SurveyId);

        if (survey is null)
        {
            return NotFound();
        }

        if (!await AuthorizeAsync(survey, SurveyOperation.ViewResponses))
        {
            return Forbid();
        }

        // One response of an anonymous survey opens under the list's rule (SurveyGroupGate): only once the survey's
        // completed responses reach its minimum group size, and only when enough responses share its status, so the one
        // abandoned response can't be read by its id. Its collector, version and context kind are a group too, decided
        // on their joint key (SurveyAnonymousAttributes): a response given through a link sent to one person, or to a
        // version only one person answered through a link, doesn't open on its own. Both refusals give one notice (the
        // Grade page's too), so a refusal doesn't tell which of the response's groups is small.
        var opening = await _list.OpenAsync(survey, response, HttpContext.RequestAborted);

        if (!opening.Shows)
        {
            await _notifier.WarningAsync(H["This survey is anonymous, and too few of its responses are like this one. It is hidden so no one can be recognized (the minimum is {0}).", opening.MinimumGroupSize]);

            return RedirectToAction(nameof(Index), new { id = survey.ItemId });
        }

        var attributes = opening.Attributes;

        var version = await _versions.GetAsync(survey, response);

        if (version?.Definition is null)
        {
            return NotFound();
        }

        var model = new SurveyResponseDetailsViewModel
        {
            Survey = survey,
            Version = version,
            Response = response,
            Label = await _serviceProvider.GetRequiredService<SurveyRespondentNames>().GetLabelAsync(survey, response, HttpContext.RequestAborted),
            ShowsVersion = attributes.ShowsVersion,
            Questions = await _shapes.BuildReviewAsync(survey, version, response, ReviewShows.All),
            Extensions = await _displayManager.BuildDisplayAsync(response, _updateModelAccessor.ModelUpdater, "DetailAdmin"),
            // Void and Delete show only when the user may use them on this response.
            CanDelete = await AuthorizeAsync(survey, SurveyOperation.DeleteResponses) && await MayRemoveAsync(survey, response),
        };

        foreach (var page in version.Definition.Pages)
        {
            model.PageNames[page.Id] = string.IsNullOrWhiteSpace(page.Title) ? page.Name : page.Title;
        }

        foreach (var category in version.Definition.ScoreCategories)
        {
            model.CategoryNames[category.Id] = category.Title ?? category.Name;
        }

        return View(model);
    }

    /// <summary>
    /// Voids a response.
    /// </summary>
    /// <param name="id">The response.</param>
    /// <param name="reason">Why.</param>
    /// <returns>A redirect to the response.</returns>
    [HttpPost]
    [Admin("surveys/responses/{id}/void", "SurveysResponseVoid")]
    public async Task<IActionResult> Void(string id, string reason)
    {
        var response = await _responseStore.FindByIdAsync(id);
        var survey = response is null ? null : await _surveyStore.FindByIdAsync(response.SurveyId);

        if (survey is null)
        {
            return NotFound();
        }

        if (!await AuthorizeAsync(survey, SurveyOperation.DeleteResponses))
        {
            return Forbid();
        }

        if (SurveyOwnWork.IsOwn(User, response))
        {
            await _notifier.ErrorAsync(H["You can't void your own response. Someone else must."]);

            return RedirectToAction(nameof(Details), new { id });
        }

        if (!await MayRemoveAsync(survey, response))
        {
            return Forbid();
        }

        var result = await _responses.VoidAsync(id, SurveyUserIds.Of(User), reason);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The response was voided."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["The response could not be voided."]);
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// Deletes a response.
    /// </summary>
    /// <param name="id">The response.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [Admin("surveys/responses/{id}/delete", "SurveysResponseDelete")]
    public async Task<IActionResult> Delete(string id)
    {
        var response = await _responseStore.FindByIdAsync(id);
        var survey = response is null ? null : await _surveyStore.FindByIdAsync(response.SurveyId);

        if (survey is null)
        {
            return NotFound();
        }

        if (!await AuthorizeAsync(survey, SurveyOperation.DeleteResponses))
        {
            return Forbid();
        }

        if (SurveyOwnWork.IsOwn(User, response))
        {
            await _notifier.ErrorAsync(H["You can't delete your own response. Someone else must."]);

            return RedirectToAction(nameof(Details), new { id });
        }

        if (!await MayRemoveAsync(survey, response))
        {
            return Forbid();
        }

        var result = await _responses.DeleteAsync(id, SurveyUserIds.Of(User));

        if (result.Error == SurveyErrorCode.Busy)
        {
            await _notifier.ErrorAsync(H["Someone changed the response meanwhile. Reload the page and try again."]);

            return RedirectToAction(nameof(Details), new { id });
        }

        if (!result.Succeeded)
        {
            await _notifier.ErrorAsync(H["The response could not be deleted."]);

            return RedirectToAction(nameof(Index), new { id = survey.ItemId });
        }

        await _notifier.SuccessAsync(H["The response was deleted."]);

        return RedirectToAction(nameof(Index), new { id = survey.ItemId });
    }

    /// <summary>
    /// Has background upkeep try again the responses of a survey it stopped trying after too many failures in a row.
    /// </summary>
    /// <param name="id">The survey.</param>
    /// <returns>A redirect to the list.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Admin("surveys/{id}/responses/retry-upkeep", "SurveysResponsesRetryUpkeep")]
    public async Task<IActionResult> RetryUpkeep(string id)
    {
        var survey = await _surveyStore.FindByIdAsync(id);

        if (survey is null)
        {
            return NotFound();
        }

        if (!await AuthorizeAsync(survey, SurveyOperation.RetryUpkeep))
        {
            return Forbid();
        }

        var cleared = await _list.RetryUpkeepAsync(survey.ItemId, HttpContext.RequestAborted);

        await _notifier.SuccessAsync(H["Background upkeep will try {0} responses again on its next run.", cleared]);

        return RedirectToAction(nameof(Index), new { id });
    }

    /// <summary>
    /// Shows the page that starts a preview: it posts the start at once (or with its button), so opening the Preview
    /// link alone creates no test response.
    /// </summary>
    /// <param name="id">The survey.</param>
    /// <param name="version">Draft to run the draft, anything else to run the published version.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("surveys/{id}/preview", "SurveysPreview")]
    public async Task<IActionResult> Preview(string id, string version = "draft")
    {
        var survey = await _surveyStore.FindByIdAsync(id);

        if (survey is null)
        {
            return NotFound();
        }

        if (!await AuthorizeAsync(survey, SurveyOperation.Manage))
        {
            return Forbid();
        }

        return View("PreviewStart", new SurveyPreviewStartViewModel
        {
            SurveyId = survey.ItemId,
            Title = survey.Title,
            Version = string.Equals(version, "published", StringComparison.OrdinalIgnoreCase) ? "published" : "draft",
        });
    }

    /// <summary>
    /// Previews a survey: runs its draft (or its published version) as a test response, left out of results and limits.
    /// </summary>
    /// <param name="id">The survey.</param>
    /// <param name="version">Draft to run the draft, anything else to run the published version.</param>
    /// <returns>A redirect to the runner in preview mode.</returns>
    [HttpPost]
    [ActionName(nameof(Preview))]
    [ValidateAntiForgeryToken]
    [Admin("surveys/{id}/preview")]
    public async Task<IActionResult> PreviewPost(string id, string version = "draft")
    {
        var survey = await _surveyStore.FindByIdAsync(id);

        if (survey is null)
        {
            return NotFound();
        }

        if (!await AuthorizeAsync(survey, SurveyOperation.Manage))
        {
            return Forbid();
        }

        var identity = _identities.Build(survey.ItemId);

        identity.IsStaff = true;
        identity.ResumeToken = null;

        var result = await _responses.StartAsync(new StartResponseRequest
        {
            SurveyId = survey.ItemId,
            Identity = identity,
            IsTest = true,
            UseDraft = !string.Equals(version, "published", StringComparison.OrdinalIgnoreCase),
        });

        if (!result.Succeeded)
        {
            await _notifier.ErrorAsync(H["The survey cannot be previewed: it has no page or no published version."]);

            return RedirectToAction(nameof(Index), new { id });
        }

        if (!string.IsNullOrEmpty(result.ResumeToken))
        {
            _identities.WriteResumeCookie(survey.ItemId, result.ResumeToken);
        }

        return Redirect(Url.Action(nameof(SurveyRunnerController.Respond), "SurveyRunner", new { area = SurveysConstants.Features.Surveys, responseId = result.Response.ItemId, preview = true }));
    }

    /// <summary>
    /// Moves a preview response to a page, to check that page without answering the ones before.
    /// </summary>
    /// <param name="id">The test response.</param>
    /// <param name="screen">The page to go to.</param>
    /// <returns>A redirect to the runner.</returns>
    [HttpPost]
    [Admin("surveys/responses/{id}/jump", "SurveysPreviewJump")]
    public async Task<IActionResult> Jump(string id, string screen)
    {
        var response = await _responseStore.FindByIdAsync(id);
        var survey = response is null ? null : await _surveyStore.FindByIdAsync(response.SurveyId);

        if (survey is null || !response.IsTest || response.Status != SurveyResponseStatus.InProgress || !response.Plan.PageOrder.Contains(screen))
        {
            return NotFound();
        }

        if (!await AuthorizeAsync(survey, SurveyOperation.Manage))
        {
            return Forbid();
        }

        response.CurrentPageId = screen;
        response.PagePath.Add(screen);
        await _responseStore.UpdateAsync(response);

        return Redirect(Url.Action(nameof(SurveyRunnerController.Respond), "SurveyRunner", new { area = SurveysConstants.Features.Surveys, responseId = id, preview = true }));
    }

    // Nobody voids or deletes their own response, which would give a failed attempt back. Voiding or deleting a
    // completed, scored response changes a given grade: every score change check must allow it (with Learning
    // Assessments, Override grades on a survey a course item owns).
    private Task<bool> MayRemoveAsync(Survey survey, SurveyResponse response)
        => _list.MayRemoveAsync(User, survey, response, HttpContext.RequestAborted);

    private Task<bool> AuthorizeAsync(Survey survey, SurveyOperation operation)
        => _surveyAuthorization.AuthorizeAsync(User, survey, operation, HttpContext.RequestAborted);
}

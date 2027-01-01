using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Controllers;

/// <summary>
/// The questions of a move, such as which role here a role of Moodle becomes, and their answers.
/// </summary>
[Admin]
[Feature(MoodleConstants.MoveFeature)]
public sealed class MoodleQuestionsController : Controller
{
    private const int MaximumFileSize = 2 * 1024 * 1024;

    private readonly IMoodleSourceStore _sources;
    private readonly IMoodleMappingService _mappings;
    private readonly MoodleSourceWorkspaces _workspaces;
    private readonly IAuthorizationService _authorizationService;
    private readonly IDisplayManager<MoodleQuestionnaire> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly INotifier _notifier;
    private readonly MoodleLedgerText _text;

    private readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleQuestionsController"/> class.
    /// </summary>
    /// <param name="sources">The sources.</param>
    /// <param name="mappings">The questions and answers.</param>
    /// <param name="workspaces">The extracted backups.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="displayManager">Builds the editor.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="text">Says what went wrong.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public MoodleQuestionsController(
        IMoodleSourceStore sources,
        IMoodleMappingService mappings,
        MoodleSourceWorkspaces workspaces,
        IAuthorizationService authorizationService,
        IDisplayManager<MoodleQuestionnaire> displayManager,
        IUpdateModelAccessor updateModelAccessor,
        INotifier notifier,
        MoodleLedgerText text,
        IHtmlLocalizer<MoodleQuestionsController> htmlLocalizer)
    {
        _sources = sources;
        _mappings = mappings;
        _workspaces = workspaces;
        _authorizationService = authorizationService;
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
        _notifier = notifier;
        _text = text;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Shows the questions.
    /// </summary>
    /// <param name="id">The source.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/moodle/{id}/questions", "LearningMoodleQuestionsEdit")]
    public Task<IActionResult> Edit(string id)
        => WithQuestionsAsync(id, async questionnaire =>
            View(ToModel(questionnaire, await _displayManager.BuildEditorAsync(questionnaire, _updateModelAccessor.ModelUpdater, isNew: false))));

    /// <summary>
    /// Saves the answers.
    /// </summary>
    /// <param name="id">The source.</param>
    /// <returns>A redirect to the move, or the page with what is wrong.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestFormLimits(ValueCountLimit = 20_000)]
    [ActionName(nameof(Edit))]
    [Admin("learning/moodle/{id}/questions", "LearningMoodleQuestionsEdit")]
    public Task<IActionResult> EditPost(string id)
        => WithQuestionsAsync(id, async questionnaire =>
        {
            var editor = await _displayManager.UpdateEditorAsync(questionnaire, _updateModelAccessor.ModelUpdater, isNew: false);

            if (!ModelState.IsValid)
            {
                return View(nameof(Edit), ToModel(questionnaire, editor));
            }

            await _mappings.SaveAsync(
                questionnaire.Source.SiteKey,
                questionnaire.Posted.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                HttpContext.RequestAborted);
            await _notifier.SuccessAsync(H["The answers were saved. The next run uses them."]);

            return RedirectToAction("Details", "MoodleMoves", new { id });
        });

    /// <summary>
    /// Downloads the saved answers, to take them to another site or keep them.
    /// </summary>
    /// <param name="id">The source.</param>
    /// <returns>The file.</returns>
    [HttpGet]
    [Admin("learning/moodle/{id}/questions/export", "LearningMoodleQuestionsExport")]
    public async Task<IActionResult> Export(string id)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (await _sources.FindByIdAsync(id, HttpContext.RequestAborted) is not { SiteKey: not null } source
            || await _mappings.GetLatestAsync(source.SiteKey, HttpContext.RequestAborted) is not { } mapping)
        {
            return NotFound();
        }

        var file = new MoodleAnswersFile { SiteKey = source.SiteKey, Answers = new Dictionary<string, string>(mapping.Answers.Values, StringComparer.Ordinal) };

        return File(JsonSerializer.SerializeToUtf8Bytes(file, MoodleAnswersFile.SerializerOptions), "application/json", "moodle-answers.json");
    }

    /// <summary>
    /// Takes answers from a file. An answer that needs a confirmation is left for the person to give on the page.
    /// </summary>
    /// <param name="id">The source.</param>
    /// <param name="file">The file.</param>
    /// <returns>A redirect to the questions.</returns>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaximumFileSize + 65_536)]
    [Admin("learning/moodle/{id}/questions/import", "LearningMoodleQuestionsImport")]
    public Task<IActionResult> Import(string id, IFormFile file)
        => WithQuestionsAsync(id, async questionnaire =>
        {
            var answers = file is null or { Length: 0 or > MaximumFileSize } ? null : await MoodleAnswersFile.ReadAsync(file.OpenReadStream(), HttpContext.RequestAborted);

            if (answers is null)
            {
                await _notifier.ErrorAsync(H["The file has no answers of a move from Moodle. Choose a file that was downloaded from this page."]);
            }
            else if (answers.SiteKey != questionnaire.Source.SiteKey)
            {
                await _notifier.ErrorAsync(H["The answers in the file are for another Moodle site."]);
            }
            else
            {
                await TakeAsync(questionnaire, answers);
            }

            return RedirectToAction(nameof(Edit), new { id });
        });

    private async Task TakeAsync(MoodleQuestionnaire questionnaire, MoodleAnswersFile file)
    {
        var questions = questionnaire.Resolved.Sections.SelectMany(section => section.Questions).ToDictionary(question => question.Key, StringComparer.Ordinal);
        var saved = questionnaire.Resolved.Saved;
        var toConfirm = file.Answers
            .Where(pair => questions.TryGetValue(pair.Key, out var question)
                && question.FindOption(pair.Value)?.Warning is not null
                && saved.Get(pair.Key) != pair.Value)
            .Select(pair => pair.Key)
            .ToHashSet(StringComparer.Ordinal);

        await _mappings.SaveAsync(
            questionnaire.Source.SiteKey,
            file.Answers.Where(pair => !toConfirm.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["The answers in the file were saved."]);

        if (toConfirm.Count > 0)
        {
            await _notifier.WarningAsync(H.Plural(
                toConfirm.Count,
                "One answer in the file was left out, because it has to be confirmed here: {1}.",
                "{0} answers in the file were left out, because they have to be confirmed here: {1}.",
                string.Join(", ", toConfirm.Select(key => questions[key].Title))));
        }
    }

    private async Task<IActionResult> WithQuestionsAsync(string id, Func<MoodleQuestionnaire, Task<IActionResult>> action)
    {
        if (!await AuthorizeAsync())
        {
            return Forbid();
        }

        if (await _sources.FindByIdAsync(id, HttpContext.RequestAborted) is not { } source)
        {
            return NotFound();
        }

        var opened = source.Files.Count == 0 ? null : await _workspaces.OpenAsync(source, HttpContext.RequestAborted);

        if (opened?.Source is null)
        {
            await _notifier.ErrorAsync(H["{0}", opened is null ? _text.DescribeRunError(new MoodleRunResult { Error = MoodleRunErrors.EmptySource }).Value : _text.DescribeBackupError(opened.Error, opened.ErrorDetail).Value]);

            return RedirectToAction("Details", "MoodleMoves", new { id });
        }

        await using var records = opened.Source;

        return await action(new MoodleQuestionnaire
        {
            Source = source,
            Resolved = await _mappings.ResolveAsync(records, HttpContext.RequestAborted),
        });
    }

    private static MoodleQuestionsViewModel ToModel(MoodleQuestionnaire questionnaire, IShape editor)
        => new()
        {
            Source = questionnaire.Source,
            Version = questionnaire.Resolved.Version,
            QuestionCount = questionnaire.Resolved.Sections.Sum(section => section.Questions.Count),
            UnansweredCount = questionnaire.Resolved.Unanswered.Count,
            Editor = editor,
        };

    private Task<bool> AuthorizeAsync()
        => _authorizationService.AuthorizeAsync(User, MoodlePermissions.MoveFromMoodle);
}

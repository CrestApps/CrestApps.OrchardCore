using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Surveys.Core.Banks;

/// <summary>
/// The editor of a bank question, as the bank's question page uses it: a new question of a type or preset, its question
/// editor built and posted through the question's display drivers, and the bank's own fields (tags, difficulty, retired)
/// applied before the question is saved through the bank manager. The page and the AI tools save bank questions through
/// it.
/// </summary>
public sealed class BankQuestionEditor
{
    private readonly IQuestionBankManager _manager;
    private readonly ISurveyControlRegistry _controls;
    private readonly IDisplayManager<SurveyQuestion> _displayManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankQuestionEditor"/> class.
    /// </summary>
    /// <param name="manager">The bank manager.</param>
    /// <param name="controls">The question types.</param>
    /// <param name="displayManager">The question editor.</param>
    public BankQuestionEditor(IQuestionBankManager manager, ISurveyControlRegistry controls, IDisplayManager<SurveyQuestion> displayManager)
    {
        _manager = manager;
        _controls = controls;
        _displayManager = displayManager;
    }

    /// <summary>
    /// Makes a new, unsaved question of a bank, of a question type or a preset (such as NPS, a rating of 0 to 10).
    /// </summary>
    /// <param name="bankId">The bank.</param>
    /// <param name="type">The question type or preset.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The question, or <see langword="null"/> when the type is unknown.</returns>
    public async Task<BankQuestion> NewAsync(string bankId, string type, CancellationToken cancellationToken = default)
    {
        var preset = _controls.GetPreset(type);
        var control = _controls.GetControl(preset?.BaseControl ?? type);

        if (control is null)
        {
            return null;
        }

        var question = await _manager.NewQuestionAsync(bankId, control.Name, cancellationToken);
        preset?.Initialize?.Invoke(question.Question);

        return question;
    }

    /// <summary>
    /// Builds the question editor of a bank question.
    /// </summary>
    /// <param name="question">The bank question.</param>
    /// <param name="updater">The model updater.</param>
    /// <param name="isNew">Whether the question is new.</param>
    /// <returns>The editor.</returns>
    public Task<IShape> BuildEditorAsync(BankQuestion question, IUpdateModel updater, bool isNew)
    {
        ArgumentNullException.ThrowIfNull(question);

        return _displayManager.BuildEditorAsync(question.Question, updater, isNew, string.Empty, string.Empty);
    }

    /// <summary>
    /// Posts the question editor of a bank question, applies the bank's fields and, when the editor took the values,
    /// saves the question through the bank manager, which checks it.
    /// </summary>
    /// <param name="question">The bank question.</param>
    /// <param name="updater">The model updater with the posted values.</param>
    /// <param name="isNew">Whether the question is new.</param>
    /// <param name="fields">The bank's fields.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The editor as the drivers rebuilt it, and the manager's result, or <see langword="null"/> when the editor
    /// refused the values (they are in the updater's model state) and nothing was saved.</returns>
    public async Task<(IShape Editor, QuestionBankSaveResult Result)> SaveAsync(BankQuestion question, IUpdateModel updater, bool isNew, BankQuestionFields fields, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(updater);
        ArgumentNullException.ThrowIfNull(fields);

        var editor = await _displayManager.UpdateEditorAsync(question.Question, updater, isNew, string.Empty, string.Empty);

        question.Tags = SplitTags(fields.Tags);
        question.Difficulty = fields.Difficulty;
        question.Retired = fields.Retired;

        if (!updater.ModelState.IsValid)
        {
            return (editor, null);
        }

        return (editor, await _manager.SaveQuestionAsync(question, isNew, cancellationToken));
    }

    /// <summary>
    /// Splits the tags the page takes as one text, separated by commas or semicolons.
    /// </summary>
    /// <param name="tags">The text.</param>
    /// <returns>The tags.</returns>
    public static List<string> SplitTags(string tags)
        => string.IsNullOrWhiteSpace(tags)
            ? []
            : tags.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}

/// <summary>
/// The bank's own fields of a bank question.
/// </summary>
public sealed class BankQuestionFields
{
    /// <summary>
    /// Gets or sets the tags, separated by commas or semicolons.
    /// </summary>
    public string Tags { get; set; }

    /// <summary>
    /// Gets or sets the difficulty, from 1 (easiest) to 5 (hardest).
    /// </summary>
    public int Difficulty { get; set; } = 3;

    /// <summary>
    /// Gets or sets a value indicating whether new draws skip the question.
    /// </summary>
    public bool Retired { get; set; }
}

using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// The new ids of the items of a copied survey, page or question, by the ids they had. A choice or a row id is unique
/// within its question only (a survey written by hand or by an AI model numbers the choices of every question 1, 2, 3), and
/// a category id among the score categories only, so an old id is always looked up among the items it belongs to.
/// </summary>
public sealed class SurveyIdMap
{
    private readonly Dictionary<string, string> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _categories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> _choices = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> _carried = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> _rows = new(StringComparer.Ordinal);

    internal SurveyIdMap()
    {
    }

    /// <summary>
    /// Gets the new id of a page, question pool, question or ending.
    /// </summary>
    /// <param name="id">The old id.</param>
    /// <returns>The new id, or the given one when the item was not copied.</returns>
    public string Item(string id)
        => Find(_items, id) ?? id;

    /// <summary>
    /// Gets the new id of a score category.
    /// </summary>
    /// <param name="id">The old id.</param>
    /// <returns>The new id, or the given one when the category was not copied.</returns>
    public string Category(string id)
        => Find(_categories, id) ?? id;

    /// <summary>
    /// Gets the new id of a choice that can answer a question: one it carries forward from another question, else one of its
    /// own. A calculated question and a calculated variable give the choices of the question their formula reads.
    /// </summary>
    /// <param name="sourceId">The old or the new id of the question, or <c>var:</c> and the name of a variable.</param>
    /// <param name="choiceId">The old id of the choice.</param>
    /// <returns>The new id, or the given one when the question was not copied or doesn't offer the choice.</returns>
    public string Choice(string sourceId, string choiceId)
        => Find(_carried, sourceId, choiceId) ?? OwnChoice(sourceId, choiceId);

    /// <summary>
    /// Gets the new id of a choice that a question holds itself, whether it offers it or carries others forward.
    /// </summary>
    /// <param name="questionId">The old or the new id of the question.</param>
    /// <param name="choiceId">The old id of the choice.</param>
    /// <returns>The new id, or the given one when the question was not copied or doesn't hold the choice.</returns>
    public string OwnChoice(string questionId, string choiceId)
        => Find(_choices, questionId, choiceId) ?? choiceId;

    /// <summary>
    /// Gets the new id of a row of a question.
    /// </summary>
    /// <param name="questionId">The old or the new id of the question.</param>
    /// <param name="rowId">The old id of the row.</param>
    /// <returns>The new id, or the given one when the question was not copied or doesn't have the row.</returns>
    public string Row(string questionId, string rowId)
        => Find(_rows, questionId, rowId) ?? rowId;

    internal void AddItem(string id, string next)
        => Add(_items, id, next);

    internal void AddCategory(string id, string next)
        => Add(_categories, id, next);

    // The choices and rows are kept under the question's new id, which is unique whatever the old one was.
    internal void AddChoice(string newQuestionId, string id, string next)
        => Add(Of(_choices, newQuestionId), id, next);

    internal void AddRow(string newQuestionId, string id, string next)
        => Add(Of(_rows, newQuestionId), id, next);

    /// <summary>
    /// Lets a question that carries choices forward find the ids of the choices it offers. They win over choices of its own
    /// with the same ids, which it doesn't offer.
    /// </summary>
    /// <param name="newQuestionId">The new id of the question.</param>
    /// <param name="sourceId">The old id of the question it carries choices forward from.</param>
    /// <param name="uncopied">The question it carries choices forward from when that one is not copied, or
    /// <see langword="null"/>.</param>
    internal void CarryChoices(string newQuestionId, string sourceId, SurveyQuestion uncopied)
    {
        if (_items.TryGetValue(sourceId, out var newSourceId))
        {
            _carried[newQuestionId] = new Dictionary<string, string>(Of(_choices, newSourceId), StringComparer.Ordinal);

            return;
        }

        foreach (var choice in uncopied?.Choices ?? [])
        {
            Add(Of(_carried, newQuestionId), choice?.Id, choice?.Id);
        }
    }

    /// <summary>
    /// Lets a calculated question or variable give the choices of a question its formula reads. The first question read
    /// wins when several have a choice with the same id.
    /// </summary>
    /// <param name="sourceId">The new id of the calculated question, or <c>var:</c> and the name of the variable.</param>
    /// <param name="newQuestionId">The new id of the question the formula reads.</param>
    /// <param name="gives">Tells by its new id whether a formula gives the id of a choice.</param>
    internal void GiveChoices(string sourceId, string newQuestionId, Func<string, bool> gives)
    {
        var offered = _carried.GetValueOrDefault(newQuestionId) is { Count: > 0 } carried ? carried : Of(_choices, newQuestionId);
        var given = Of(_carried, sourceId);

        foreach (var (id, next) in offered)
        {
            if (gives(next))
            {
                given.TryAdd(id, next);
            }
        }
    }

    private static void Add(Dictionary<string, string> ids, string id, string next)
    {
        if (!string.IsNullOrEmpty(id))
        {
            ids[id] = next;
        }
    }

    private static Dictionary<string, string> Of(Dictionary<string, Dictionary<string, string>> byQuestion, string questionId)
    {
        if (!byQuestion.TryGetValue(questionId ?? string.Empty, out var ids))
        {
            byQuestion[questionId ?? string.Empty] = ids = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        return ids;
    }

    private static string Find(Dictionary<string, string> ids, string id)
        => id is null ? null : ids.GetValueOrDefault(id);

    private string Find(Dictionary<string, Dictionary<string, string>> byQuestion, string questionId, string id)
        => byQuestion.TryGetValue(Item(questionId) ?? string.Empty, out var ids) ? Find(ids, id) : null;
}

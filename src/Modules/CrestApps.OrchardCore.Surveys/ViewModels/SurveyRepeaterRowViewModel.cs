using System.Globalization;

namespace CrestApps.OrchardCore.Surveys.ViewModels;

/// <summary>
/// One row of a list an editor edits (a choice, an ending, a branch, a pool), rendered by one partial for the rows the
/// item has and for the template new rows are made from, so both always carry the same fields.
/// </summary>
/// <typeparam name="TEditor">The editor's model.</typeparam>
public sealed class SurveyRepeaterRowViewModel<TEditor>
{
    /// <summary>
    /// The text that stands for the row's position in the template; the list script replaces it.
    /// </summary>
    public const string TemplateIndex = "__index__";

    /// <summary>
    /// The text that stands for a new id in the template; the list script replaces it with a new id per row.
    /// </summary>
    public const string TemplateId = "__id__";

    /// <summary>
    /// Gets the editor's model.
    /// </summary>
    public TEditor Editor { get; init; }

    /// <summary>
    /// Gets the input name of the list, such as <c>SurveyChoices.Choices</c>.
    /// </summary>
    public string Prefix { get; init; }

    /// <summary>
    /// Gets the input name of the list of rules that runs beside the rows, when there is one.
    /// </summary>
    public string RulesPrefix { get; init; }

    /// <summary>
    /// Gets the input name the rows share, such as the radio that picks the default ending, when there is one.
    /// </summary>
    public string SharedName { get; init; }

    /// <summary>
    /// Gets the position of the row, or <see langword="null"/> for the template.
    /// </summary>
    public int? Index { get; init; }

    /// <summary>
    /// Gets whether this is the template new rows are made from.
    /// </summary>
    public bool IsTemplate => Index is null;

    /// <summary>
    /// Gets the position as the input names write it.
    /// </summary>
    public string Key => Index?.ToString(CultureInfo.InvariantCulture) ?? TemplateIndex;

    /// <summary>
    /// Gets the input name of a field of the row.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns>The input name.</returns>
    public string Name(string field) => $"{Prefix}[{Key}].{field}";

    /// <summary>
    /// Gets the input id of a field of the row, as the list script renumbers it.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <returns>The input id.</returns>
    public string Id(string field) => $"{Prefix.Replace('.', '_').Replace('[', '_').Replace(']', '_')}_{Key}__{field}";

    /// <summary>
    /// Gets the input name of the row's rule.
    /// </summary>
    public string RuleName => $"{RulesPrefix}[{Key}]";
}

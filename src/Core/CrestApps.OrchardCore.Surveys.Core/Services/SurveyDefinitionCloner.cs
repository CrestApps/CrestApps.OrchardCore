using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys.Core.Controls.Boolean;
using CrestApps.OrchardCore.Surveys.Core.Controls.Calculated;
using CrestApps.OrchardCore.Surveys.Core.Logic;
using CrestApps.OrchardCore.Surveys.Models;
using OrchardCore;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// Copies definitions and questions, and gives copies new ids while keeping every reference between them.
/// </summary>
public static partial class SurveyDefinitionCloner
{
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.General);

    /// <summary>
    /// Makes a deep copy of a definition with the same ids.
    /// </summary>
    /// <param name="definition">The definition.</param>
    /// <returns>The copy.</returns>
    public static SurveyDefinition Clone(SurveyDefinition definition)
        => definition is null ? null : JsonSerializer.Deserialize<SurveyDefinition>(JsonSerializer.Serialize(definition, _options), _options);

    /// <summary>
    /// Makes a deep copy of a question with the same ids.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <returns>The copy.</returns>
    public static SurveyQuestion Clone(SurveyQuestion question)
        => question is null ? null : JsonSerializer.Deserialize<SurveyQuestion>(JsonSerializer.Serialize(question, _options), _options);

    /// <summary>
    /// Gives every page, question, choice, row, pool, branch, ending, category, band and quota of a definition a new id,
    /// and rewrites every reference to the old ids.
    /// </summary>
    /// <param name="definition">The definition, changed in place.</param>
    /// <param name="survey">The survey the copy goes in, whose items keep their ids, or <see langword="null"/> when the copy
    /// is a survey of its own: a copied question may carry choices forward from one of its questions.</param>
    /// <returns>The new ids by the old ones, without those of branches, bands and quotas, which nothing refers to: an AI
    /// model may give one the id of a question.</returns>
    public static SurveyIdMap RegenerateIds(SurveyDefinition definition, SurveyDefinition survey = null)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var map = new SurveyIdMap();

        string Next(string id)
        {
            var next = IdGenerator.GenerateId();
            map.AddItem(id, next);

            return next;
        }

        foreach (var page in definition.Pages)
        {
            page.Id = Next(page.Id);

            foreach (var pool in page.Pools)
            {
                pool.Id = Next(pool.Id);
            }

            foreach (var branch in page.Branches)
            {
                branch.Id = IdGenerator.GenerateId();
            }

            foreach (var question in page.Questions)
            {
                AssignNewIds(question, map);
            }
        }

        foreach (var ending in definition.Endings)
        {
            ending.Id = Next(ending.Id);
        }

        foreach (var category in definition.ScoreCategories)
        {
            var next = IdGenerator.GenerateId();
            map.AddCategory(category.Id, next);
            category.Id = next;
        }

        foreach (var band in definition.ScoreBands)
        {
            band.Id = IdGenerator.GenerateId();
        }

        foreach (var quota in definition.Quotas)
        {
            quota.Id = IdGenerator.GenerateId();
        }

        foreach (var question in definition.Pages.SelectMany(page => page.Questions))
        {
            CarryChoices(question, survey, map);
        }

        GiveFormulaChoices(definition, survey, map);
        RemapReferences(definition, map);

        return map;
    }

    /// <summary>
    /// Gives a question and its choices and rows new ids, and rewrites the references inside the question.
    /// </summary>
    /// <param name="question">The question, changed in place.</param>
    /// <param name="survey">The survey the copy goes in, whose items keep their ids, or <see langword="null"/>: the question
    /// may carry choices forward from one of its questions.</param>
    /// <returns>The new ids by the old ones.</returns>
    public static SurveyIdMap RegenerateIds(SurveyQuestion question, SurveyDefinition survey = null)
    {
        ArgumentNullException.ThrowIfNull(question);

        var map = new SurveyIdMap();

        AssignNewIds(question, map);
        CarryChoices(question, survey, map);
        RemapQuestion(question, map);

        return map;
    }

    /// <summary>
    /// Gives the choices and rows of a question the ids of the matching choices and rows of an earlier copy of it, and
    /// rewrites the references inside the question (scoring keys, choice rules) to them. A choice matches by text, then by
    /// value, then by position; a row by text, then by name, then by position. A value or name that only gives the item's
    /// place (1, 2, 3, or r1, r2, r3, as a spreadsheet or a QTI file without identifiers gives) identifies nothing, so it
    /// is not matched on: choices put in another order, or a new one added at the top, keep their ids. Choices and rows of
    /// the earlier copy that match nothing are kept, retired, so answers given to them still read. A retired choice or row
    /// comes back only when the same text returns: it never takes part in the key or position passes, so a new item never
    /// takes the id (and the answers) of one that was dropped earlier.
    /// </summary>
    /// <param name="question">The new copy of the question, changed in place.</param>
    /// <param name="previous">The earlier copy.</param>
    /// <returns>The kept ids by the new copy's ids.</returns>
    public static SurveyIdMap KeepIds(SurveyQuestion question, SurveyQuestion previous)
        => KeepIds(question, previous, null);

    /// <summary>
    /// Gives the choices and rows of a question the ids of the matching choices and rows of an earlier copy of it, as
    /// <see cref="KeepIds(SurveyQuestion, SurveyQuestion)"/> does, and reports each item matched by its position only
    /// (its text changed and neither side has a key), so the author can see the earlier answers it now holds.
    /// </summary>
    /// <param name="question">The new copy of the question, changed in place.</param>
    /// <param name="previous">The earlier copy.</param>
    /// <param name="positionMatches">Receives, for each item matched by its position only, the earlier text and the new
    /// text; <see langword="null"/> to report nothing.</param>
    /// <returns>The kept ids by the new copy's ids.</returns>
    public static SurveyIdMap KeepIds(SurveyQuestion question, SurveyQuestion previous, ICollection<SurveyPositionMatch> positionMatches)
    {
        ArgumentNullException.ThrowIfNull(question);

        var map = new SurveyIdMap();

        if (previous is null)
        {
            return map;
        }

        var keptChoices = Match(question.Choices, previous.Choices, choice => choice.Id, (choice, id) => choice.Id = id, choice => choice.Value, choice => choice.Text, choice => choice.Retired, (id, kept) => map.AddChoice(question.Id, id, kept), positionMatches);

        foreach (var choice in keptChoices)
        {
            choice.Retired = true;
            question.Choices.Add(choice);
        }

        var keptRows = Match(question.Rows, previous.Rows, row => row.Id, (row, id) => row.Id = id, row => row.Name, row => row.Text, row => row.Retired, (id, kept) => map.AddRow(question.Id, id, kept), positionMatches);

        foreach (var row in keptRows)
        {
            row.Retired = true;
            question.Rows.Add(row);
        }

        RemapQuestion(question, map);

        return map;
    }

    // Matches incoming items to earlier ones (by text, then by key, then by position), gives each matched item the
    // earlier id, and returns the earlier items nothing matched. A key that only gives the item's place is no key. An
    // earlier item already retired comes back only by its text: never by key or position, which would hand its id and
    // answers to a new item.
    private static List<T> Match<T>(
        List<T> incoming,
        List<T> earlier,
        Func<T, string> id,
        Action<T, string> setId,
        Func<T, string> key,
        Func<T, string> text,
        Func<T, bool> retired,
        Action<string, string> addKept,
        ICollection<SurveyPositionMatch> positionMatches)
        where T : class
    {
        incoming ??= [];
        var earlierList = earlier ?? [];
        var left = earlierList.Where(item => item is not null && !string.IsNullOrEmpty(id(item))).ToList();
        var matched = new T[incoming.Count];

        string IncomingKey(int index)
            => RealKey(key(incoming[index]), index);

        string EarlierKey(T item)
            => RealKey(key(item), earlierList.IndexOf(item));

        void Pass(Func<int, string> incomingValue, Func<T, string> earlierValue, bool withRetired)
        {
            for (var i = 0; i < incoming.Count; i++)
            {
                if (matched[i] is not null || incoming[i] is null || string.IsNullOrWhiteSpace(incomingValue(i)))
                {
                    continue;
                }

                var value = incomingValue(i).Trim();
                var found = left.FirstOrDefault(item => (withRetired || !retired(item)) && string.Equals(earlierValue(item)?.Trim(), value, StringComparison.OrdinalIgnoreCase));

                if (found is not null)
                {
                    matched[i] = found;
                    left.Remove(found);
                }
            }
        }

        Pass(i => text(incoming[i]), text, withRetired: true);
        Pass(IncomingKey, EarlierKey, withRetired: false);

        // By position, only for items without a key on either side: the item at the same place, when it was not taken
        // by another. An item with a key that matched nothing is new, and the earlier one it replaces stays, retired.
        for (var i = 0; i < incoming.Count && i < earlierList.Count; i++)
        {
            if (matched[i] is null
                && incoming[i] is not null
                && earlierList[i] is not null
                && string.IsNullOrWhiteSpace(IncomingKey(i))
                && string.IsNullOrWhiteSpace(EarlierKey(earlierList[i]))
                && !retired(earlierList[i])
                && left.Contains(earlierList[i]))
            {
                matched[i] = earlierList[i];
                left.Remove(earlierList[i]);
                positionMatches?.Add(new SurveyPositionMatch { Position = i + 1, EarlierText = text(earlierList[i]), Text = text(incoming[i]) });
            }
        }

        for (var i = 0; i < incoming.Count; i++)
        {
            if (matched[i] is null)
            {
                continue;
            }

            var keptId = id(matched[i]);
            addKept(id(incoming[i]), keptId);
            setId(incoming[i], keptId);
        }

        return left;
    }

    /// <summary>
    /// Gets a value or name that identifies an item, or <see langword="null"/> when it only gives the item's place in its
    /// list: its number from 1, alone or after letters (1, 2, r1, r2), as files without identifiers number their items.
    /// </summary>
    /// <param name="key">The value or name.</param>
    /// <param name="index">The item's place in its list, from 0.</param>
    /// <returns>The key, or <see langword="null"/>.</returns>
    internal static string RealKey(string key, int index)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        var trimmed = key.Trim();
        var digits = trimmed.Length;

        while (digits > 0 && char.IsAsciiDigit(trimmed[digits - 1]))
        {
            digits--;
        }

        var positional = digits < trimmed.Length
            && trimmed[..digits].All(char.IsAsciiLetter)
            && int.TryParse(trimmed[digits..], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number == index + 1;

        return positional ? null : trimmed;
    }

    private static void AssignNewIds(SurveyQuestion question, SurveyIdMap map)
    {
        var questionId = IdGenerator.GenerateId();
        map.AddItem(question.Id, questionId);
        question.Id = questionId;

        foreach (var choice in question.Choices)
        {
            // A yes or no question is answered true or false whatever its choices, so a choice an AI model gave that id
            // keeps it, and with it the right answer and the rules. An id is unique within its question only.
            var next = choice.Id is BooleanValues.True or BooleanValues.False ? choice.Id : IdGenerator.GenerateId();
            map.AddChoice(questionId, choice.Id, next);
            choice.Id = next;
        }

        foreach (var row in question.Rows)
        {
            var next = IdGenerator.GenerateId();
            map.AddRow(questionId, row.Id, next);
            row.Id = next;
        }
    }

    // A question that carries choices forward offers those of the other question, and its key and the rules on it name them.
    private static void CarryChoices(SurveyQuestion question, SurveyDefinition survey, SurveyIdMap map)
    {
        if (!string.IsNullOrEmpty(question.ChoicesFrom))
        {
            map.CarryChoices(question.Id, question.ChoicesFrom, survey is null ? null : SurveyDefinitions.FindQuestion(survey, question.ChoicesFrom));
        }
    }

    // A choice without a value of its own counts as its id in a formula (see SurveyChoiceControlHandlerBase), so a rule on a
    // calculated variable or question can name a choice of a question the formula reads.
    private static void GiveFormulaChoices(SurveyDefinition definition, SurveyDefinition survey, SurveyIdMap map)
    {
        var questions = definition.Pages.SelectMany(page => page.Questions).ToList();
        var variables = (definition.Variables ?? []).Where(variable => variable?.Kind == VariableKind.Calculated && !string.IsNullOrEmpty(variable.Name)).ToList();
        var valued = questions.SelectMany(question => question.Choices).Where(choice => choice.Value is not null).Select(choice => choice.Id).ToHashSet(StringComparer.Ordinal);
        var fields = new Dictionary<string, (string QuestionId, string Formula)>(StringComparer.OrdinalIgnoreCase);

        // A formula names the questions it reads. A name the survey already has is that question, not the copy, which gets
        // another name.
        var uncopied = SurveyDefinitions.Questions(survey).Select(item => item.Question.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var question in questions.Where(question => !string.IsNullOrEmpty(question.Name) && !uncopied.Contains(question.Name)))
        {
            fields.TryAdd(question.Name, (question.Id, FormulaOf(question)));
        }

        foreach (var variable in variables)
        {
            fields.TryAdd(variable.Name, (null, variable.Formula));
            fields.TryAdd(SurveyConditionSources.VariablePrefix + variable.Name, (null, variable.Formula));
        }

        foreach (var variable in variables)
        {
            Give(SurveyConditionSources.VariablePrefix + variable.Name, variable.Formula, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }

        foreach (var question in questions)
        {
            Give(question.Id, FormulaOf(question), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }

        void Give(string sourceId, string formula, HashSet<string> read)
        {
            foreach (var name in FormulaField().Matches(formula ?? string.Empty).Select(match => match.Groups[1].Value.Trim()))
            {
                // A row of a question is read as the name of the question, a dot and the name of the row.
                if (!read.Add(name) || (!fields.TryGetValue(name, out var field) && !fields.TryGetValue(name.Split('.', 2)[0], out field)))
                {
                    continue;
                }

                if (field.Formula is not null)
                {
                    Give(sourceId, field.Formula, read);
                }
                else if (field.QuestionId is not null)
                {
                    map.GiveChoices(sourceId, field.QuestionId, choiceId => !valued.Contains(choiceId));
                }
            }
        }
    }

    // The formula of a question that has one, whatever its type is named.
    private static string FormulaOf(SurveyQuestion question)
    {
        var setting = question.Settings?.FirstOrDefault(item => string.Equals(item.Key, nameof(CalculatedSettings.Formula), StringComparison.OrdinalIgnoreCase)).Value;

        return setting is JsonValue value && value.TryGetValue(out string formula) ? formula : null;
    }

    [GeneratedRegex(@"\[([^\[\]]+)\]")]
    private static partial Regex FormulaField();

    private static void RemapReferences(SurveyDefinition definition, SurveyIdMap map)
    {
        foreach (var page in definition.Pages)
        {
            RemapVisibility(page.Visibility, map);

            foreach (var branch in page.Branches)
            {
                RemapRule(branch.Rule, map);
                branch.TargetId = map.Item(branch.TargetId);
            }

            foreach (var question in page.Questions)
            {
                question.PoolId = map.Item(question.PoolId);
                RemapQuestion(question, map);
            }
        }

        foreach (var ending in definition.Endings)
        {
            RemapVisibility(ending.Condition, map);
        }

        foreach (var quota in definition.Quotas)
        {
            RemapRule(quota.Rule, map);
            quota.EndingId = map.Item(quota.EndingId);
        }

        RemapTranslations(definition, map);
    }

    // Translation keys name items by id (title:{question}, choice:{question}:{choice}...; see SurveyTextKeys), so the ids
    // after the kind follow their items.
    private static void RemapTranslations(SurveyDefinition definition, SurveyIdMap map)
    {
        if (definition.Translations is not { Count: > 0 })
        {
            return;
        }

        foreach (var culture in definition.Translations.Keys.ToList())
        {
            if (definition.Translations[culture] is not { } texts)
            {
                continue;
            }

            definition.Translations[culture] = texts.ToDictionary(pair => RemapKey(pair.Key, map), pair => pair.Value, StringComparer.Ordinal);
        }

        if (definition.TranslationSources is not { Count: > 0 })
        {
            return;
        }

        foreach (var culture in definition.TranslationSources.Keys.ToList())
        {
            if (definition.TranslationSources[culture] is not { } sources)
            {
                continue;
            }

            definition.TranslationSources[culture] = sources.ToDictionary(pair => RemapKey(pair.Key, map), pair => pair.Value, StringComparer.Ordinal);
        }
    }

    /// <summary>
    /// Copies the translations of items to the copies of them a map names: every translated text, and the fingerprint of
    /// its original, whose key names an old id is added again under the new ids. The original keys stay.
    /// </summary>
    /// <param name="definition">The definition holding both the items and their copies, changed in place.</param>
    /// <param name="map">The ids of the copies by the ids of the items.</param>
    public static void CopyTranslations(SurveyDefinition definition, SurveyIdMap map)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(map);

        CopyKeys(definition.Translations, map);
        CopyKeys(definition.TranslationSources, map);
    }

    private static void CopyKeys(Dictionary<string, Dictionary<string, string>> cultures, SurveyIdMap map)
    {
        foreach (var texts in (cultures ?? []).Values)
        {
            if (texts is null)
            {
                continue;
            }

            foreach (var (key, value) in texts.ToList())
            {
                var copied = RemapKey(key, map);

                if (!string.Equals(copied, key, StringComparison.Ordinal))
                {
                    texts.TryAdd(copied, value);
                }
            }
        }
    }

    private static string RemapKey(string key, SurveyIdMap map)
    {
        if (string.IsNullOrEmpty(key) || !key.Contains(':'))
        {
            return key;
        }

        var parts = key.Split(':', 3);

        if (parts.Length == 3)
        {
            parts[2] = parts[0] == "row" ? map.Row(parts[1], parts[2]) : map.OwnChoice(parts[1], parts[2]);
        }

        parts[1] = map.Item(parts[1]);

        return string.Join(':', parts);
    }

    private static void RemapQuestion(SurveyQuestion question, SurveyIdMap map)
    {
        RemapVisibility(question.Visibility, map);
        RemapRule(question.RequiredWhen, map);
        RemapRule(question.EnabledWhen, map);
        question.ChoicesFrom = map.Item(question.ChoicesFrom);

        foreach (var choice in question.Choices)
        {
            RemapVisibility(choice.Visibility, map);
        }

        var scoring = question.Scoring;

        if (scoring is null)
        {
            return;
        }

        scoring.CategoryId = map.Category(scoring.CategoryId);
        scoring.ChoicePoints = scoring.ChoicePoints.ToDictionary(pair => map.Choice(question.Id, pair.Key), pair => pair.Value, StringComparer.Ordinal);
        scoring.CorrectChoiceIds = scoring.CorrectChoiceIds.Select(id => map.Choice(question.Id, id)).ToList();
        scoring.Pairs = scoring.Pairs.ToDictionary(pair => map.Row(question.Id, pair.Key), pair => map.Choice(question.Id, pair.Value), StringComparer.Ordinal);
        scoring.ChoiceFeedback = scoring.ChoiceFeedback.ToDictionary(pair => map.Choice(question.Id, pair.Key), pair => pair.Value, StringComparer.Ordinal);
    }

    private static void RemapVisibility(SurveyVisibility visibility, SurveyIdMap map)
    {
        if (visibility is not null)
        {
            RemapRule(visibility.Rule, map);
        }
    }

    private static void RemapRule(ConditionRule rule, SurveyIdMap map)
    {
        if (rule is null)
        {
            return;
        }

        foreach (var condition in rule.Conditions)
        {
            if (condition is null)
            {
                continue;
            }

            // The values name choices of the question the condition reads, of a row of it too.
            var questionId = condition.Source?.Split('.', 2)[0];
            condition.Values = condition.Values?.Select(value => map.Choice(questionId, value)).ToList() ?? [];
            condition.Source = MapSource(condition.Source, map);
        }

        foreach (var group in rule.Groups ?? [])
        {
            RemapRule(group, map);
        }
    }

    private static string MapSource(string source, SurveyIdMap map)
    {
        if (string.IsNullOrEmpty(source))
        {
            return source;
        }

        // A category score source names the category by id (or by name, which stays).
        if (source.StartsWith("score:", StringComparison.Ordinal))
        {
            return "score:" + map.Category(source.Substring(6));
        }

        if (source.Contains(':'))
        {
            return source;
        }

        var dot = source.IndexOf('.');

        if (dot < 0)
        {
            return map.Item(source);
        }

        var questionId = source.Substring(0, dot);

        return map.Item(questionId) + "." + map.Row(questionId, source.Substring(dot + 1));
    }
}

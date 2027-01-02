using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Conditions;
using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Logic;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Core.Translations;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using OrchardCore;

namespace CrestApps.OrchardCore.Surveys.AI.Services;

/// <summary>
/// Adds the pages a model wrote to a draft, with all that belongs to them: endings, variables, score categories, score
/// bands, quotas, scoring and translations. The new items get new ids, and the references to them follow; what they refer
/// to in the draft stays, and what the model repeats of the draft is the draft's own. What is not added is reported.
/// </summary>
public static class SurveyDraftMerger
{
    /// <summary>
    /// Adds what a model wrote to a draft.
    /// </summary>
    /// <param name="draft">The draft, changed in place unless a name is used twice.</param>
    /// <param name="added">What the model wrote, changed in place.</param>
    /// <param name="registry">The question type registry.</param>
    /// <returns>What was not added. When a new question or variable has a name the draft uses, nothing is added, because
    /// rules, piping and formulas would read the wrong one.</returns>
    public static SurveyDraftMergeResult Append(SurveyDefinition draft, SurveyDefinition added, ISurveyControlRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(added);
        ArgumentNullException.ThrowIfNull(registry);

        // A variable the model repeats as it is, is the draft's own.
        added.Variables.RemoveAll(variable => string.IsNullOrEmpty(variable.Name) || draft.Variables.Exists(own => IsSame(own, variable)));

        var reused = ReusedNames(draft, added);

        if (reused.Length > 0)
        {
            return new SurveyDraftMergeResult { ReusedNames = reused };
        }

        var notAdded = new List<string>();
        var known = SurveyTextCatalog.KnownKeys(draft);
        var questions = SurveyDefinitions.Questions(draft).Select(item => item.Question).ToList();

        ReuseEndings(draft, added, notAdded);
        ReuseQuotas(draft, added, notAdded);

        // Score categories get their ids here: one the draft already has keeps the draft's.
        var nameCategories = AddCategories(draft, added);

        SurveyDefinitionCloner.RegenerateIds(added, draft);
        nameCategories();

        AddPages(draft, added);
        AddEndings(draft, added);
        AddQuotas(draft, added);
        AddBands(draft, added, notAdded);
        draft.Variables.AddRange(added.Variables);
        var madeScored = TakeScoring(draft, added, questions, registry, notAdded);
        var withoutPoints = draft.Scoring.Enabled ? GiveNoPoints(SurveyDefinitions.Questions(added).Select(item => item.Question), registry) : [];
        NoteSettings(draft, added, notAdded);

        foreach (var (culture, texts) in added.Translations)
        {
            if (!string.IsNullOrWhiteSpace(culture) && texts is { Count: > 0 })
            {
                SurveyTranslations.Merge(draft, culture, texts.Where(text => !known.Contains(text.Key)), overwrite: false);
            }
        }

        return new SurveyDraftMergeResult { NotAdded = notAdded, MadeScored = madeScored, WithoutPoints = withoutPoints };
    }

    private static string[] ReusedNames(SurveyDefinition draft, SurveyDefinition added)
    {
        var used = Names(draft).Where(name => !string.IsNullOrEmpty(name)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return Names(added)
            .Where(name => name is not null && used.Contains(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static IEnumerable<string> Names(SurveyDefinition definition)
        => SurveyDefinitions.Questions(definition).Select(item => item.Question.Name)
            .Concat(definition.Variables.Select(variable => variable.Name));

    // An ending the model repeats is the draft's own: branches and quotas keep going to it by its id, and it keeps its texts
    // and its condition.
    private static void ReuseEndings(SurveyDefinition draft, SurveyDefinition added, List<string> notAdded)
    {
        foreach (var ending in added.Endings.ToArray())
        {
            var own = draft.Endings.Find(item => LeadsTo(item.Id, ending) && MayBe(item, ending)) ?? draft.Endings.Find(item => IsSame(item, ending));
            var branches = added.Pages.SelectMany(page => page.Branches).Where(branch => branch.TargetKind != BranchTargetKind.Page && LeadsTo(branch.TargetId, ending)).ToArray();
            var quotas = added.Quotas.Where(quota => LeadsTo(quota.EndingId, ending)).ToArray();

            // A default ending of the new pages has no use beside the draft's own, unless something else leads to it.
            var unused = ending.IsDefault
                && branches.Length == 0
                && quotas.Length == 0
                && !HasCondition(ending)
                && draft.Endings.Exists(item => item.IsDefault);

            if (own is null && !unused)
            {
                continue;
            }

            var kept = own ?? draft.Endings.Find(item => item.IsDefault);

            if (!Repeats(kept, ending))
            {
                notAdded.Add($"another title, message, address or condition for the ending {kept.Name ?? kept.Title}");
            }

            foreach (var branch in branches)
            {
                branch.TargetId = own.Id;
            }

            foreach (var quota in quotas)
            {
                quota.EndingId = own.Id;
            }

            added.Endings.Remove(ending);
        }
    }

    // A quota the model repeats is the draft's own, and keeps its limit and its rule.
    private static void ReuseQuotas(SurveyDefinition draft, SurveyDefinition added, List<string> notAdded)
    {
        foreach (var quota in added.Quotas.ToArray())
        {
            var own = string.IsNullOrEmpty(quota.Id) ? null : draft.Quotas.Find(item => item.Id == quota.Id);

            if (own is not null && !Repeats(own, quota))
            {
                notAdded.Add($"another limit, rule or action for the quota {own.Name}");
            }

            if (own is not null || draft.Quotas.Exists(item => !string.IsNullOrEmpty(item.Name) && string.Equals(item.Name, quota.Name, StringComparison.OrdinalIgnoreCase) && Repeats(item, quota)))
            {
                added.Quotas.Remove(quota);
            }
        }
    }

    // Adds the categories the draft doesn't have, and answers how to name them, and the draft's own, in the questions and
    // rules of the new pages once every other item has its new id.
    private static Action AddCategories(SurveyDefinition draft, SurveyDefinition added)
    {
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var category in added.ScoreCategories)
        {
            var written = category.Id;
            var own = Category(draft, written) ?? Category(draft, category.Name);

            if (own is null)
            {
                category.Id = IdGenerator.GenerateId();
                draft.ScoreCategories.Add(category);
                own = category;
            }

            if (!string.IsNullOrEmpty(written))
            {
                ids[written] = own.Id;
            }
        }

        added.ScoreCategories.Clear();

        string Find(string reference)
            => reference is null ? null : ids.GetValueOrDefault(reference) ?? Category(draft, reference)?.Id;

        var scorings = SurveyDefinitions.Questions(added)
            .Select(item => (item.Question.Scoring, Id: Find(item.Question.Scoring?.CategoryId)))
            .Where(item => item.Id is not null)
            .ToList();

        var conditions = SurveyDefinitions.Rules(added)
            .SelectMany(Conditions)
            .Where(condition => condition.Source?.StartsWith(SurveyConditionSources.ScorePrefix, StringComparison.Ordinal) == true)
            .Select(condition => (Condition: condition, Id: Find(condition.Source[SurveyConditionSources.ScorePrefix.Length..])))
            .Where(item => item.Id is not null)
            .ToList();

        return () =>
        {
            foreach (var (scoring, id) in scorings)
            {
                scoring.CategoryId = id;
            }

            foreach (var (condition, id) in conditions)
            {
                condition.Source = SurveyConditionSources.ScorePrefix + id;
            }
        };
    }

    private static ScoreCategory Category(SurveyDefinition draft, string reference)
        => string.IsNullOrWhiteSpace(reference)
            ? null
            : draft.ScoreCategories.Find(item => string.Equals(item.Id, reference, StringComparison.Ordinal))
                ?? draft.ScoreCategories.Find(item => string.Equals(item.Name, reference, StringComparison.OrdinalIgnoreCase));

    private static void AddPages(SurveyDefinition draft, SurveyDefinition added)
    {
        var names = draft.Pages.Select(page => page.Name).Where(name => name is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var page in added.Pages)
        {
            for (var number = draft.Pages.Count + 1; string.IsNullOrWhiteSpace(page.Name) || !names.Add(page.Name); number++)
            {
                page.Name = $"page_{number}";
            }

            draft.Pages.Add(page);
        }
    }

    private static void AddEndings(SurveyDefinition draft, SurveyDefinition added)
    {
        var names = draft.Endings.Select(ending => ending.Name).Where(name => name is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var ending in added.Endings)
        {
            ending.Name = UniqueName(names, ending.Name);
            ending.IsDefault = false;
            draft.Endings.Add(ending);
        }
    }

    private static void AddQuotas(SurveyDefinition draft, SurveyDefinition added)
    {
        var names = draft.Quotas.Select(quota => quota.Name).Where(name => name is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var quota in added.Quotas)
        {
            quota.Name = UniqueName(names, quota.Name);
            draft.Quotas.Add(quota);
        }
    }

    private static string UniqueName(HashSet<string> names, string name)
    {
        var unique = name;

        for (var number = 2; !string.IsNullOrWhiteSpace(name) && !names.Add(unique); number++)
        {
            unique = $"{name}_{number}";
        }

        return unique;
    }

    // Two bands can't start at the same percent, so the draft's own stays. A new band never changes who passes: where the
    // draft decides that already, the band takes over the pass or fail of the one it splits, or leaves it to the pass mark.
    private static void AddBands(SurveyDefinition draft, SurveyDefinition added, List<string> notAdded)
    {
        var before = new SurveyDefinition { Scoring = draft.Scoring, ScoreBands = [.. draft.ScoreBands] };

        foreach (var band in added.ScoreBands)
        {
            var own = draft.ScoreBands.Find(item => item.MinPercent == band.MinPercent);

            if (own is null)
            {
                if (draft.Scoring?.Enabled == true || SurveyPassRule.Decide(before, band.MinPercent) is not null)
                {
                    if (ChangesWhoPasses(before, band, before.ScoreBands.Concat(added.ScoreBands)))
                    {
                        notAdded.Add($"whether a score from {band.MinPercent.ToString(CultureInfo.InvariantCulture)} percent on passes");
                    }

                    band.Passing = SurveyPassRule.FindBand(before, band.MinPercent)?.Passing;
                }

                draft.ScoreBands.Add(band);
            }
            else if (!IsSameText(own.Label, band.Label) || !IsSameText(own.Message, band.Message) || (band.Passing is not null && own.Passing != band.Passing))
            {
                notAdded.Add($"a second score band that starts at {band.MinPercent.ToString(CultureInfo.InvariantCulture)} percent");
            }
        }
    }

    // Whether a band, as the model wrote it, passes or fails a score that the draft decides otherwise. A band starts at its
    // percent and ends where the next one starts, so a pass mark in between decides both ways.
    private static bool ChangesWhoPasses(SurveyDefinition before, ScoreBand band, IEnumerable<ScoreBand> bands)
    {
        if (band.Passing is null)
        {
            return false;
        }

        var end = bands.Select(item => item.MinPercent).Where(percent => percent > band.MinPercent).DefaultIfEmpty(decimal.MaxValue).Min();

        return SurveyPassRule.Decide(before, band.MinPercent) != band.Passing
            || (SurveyPassRule.FindBand(before, band.MinPercent)?.Passing is null
                && before.Scoring?.PassMarkPercent is { } mark
                && mark > band.MinPercent
                && mark < end);
    }

    // Pages of a quiz make a survey that is not scored one that is, and answers whether they did. What its author has set
    // stays either way.
    private static bool TakeScoring(SurveyDefinition draft, SurveyDefinition added, List<SurveyQuestion> questions, ISurveyControlRegistry registry, List<string> notAdded)
    {
        // An imported draft can have none.
        draft.Scoring ??= new SurveyScoringSettings();

        var madeScored = !draft.Scoring.Enabled && added.Scoring.Enabled;

        if (madeScored)
        {
            draft.Scoring = Fill(draft.Scoring, added.Scoring);

            // The survey's own questions were not written for a score.
            GiveNoPoints(questions, registry);
        }

        if (SaysMore(draft.Scoring, added.Scoring, new SurveyScoringSettings()))
        {
            notAdded.Add("the scoring settings");
        }

        return madeScored;
    }

    // Gives no points to the questions with neither points nor a right answer, and answers their names. Such a question would
    // count 0 out of the default points, so nobody could reach the pass mark, and a written answer would wait for a grader.
    // A person grades some types whatever key they have, so only points say that such a question counts.
    private static string[] GiveNoPoints(IEnumerable<SurveyQuestion> questions, ISurveyControlRegistry registry)
    {
        var names = new List<string>();

        foreach (var question in questions)
        {
            if (question.Scoring?.Points is null
                && registry.GetScorer(question.ControlType) is { } scorer
                && (registry.GetControl(question.ControlType)?.Has(SurveyControlCapabilities.ManuallyGraded) == true || !SurveyScoringKeys.HasKey(question, scorer)))
            {
                (question.Scoring ??= new SurveyQuestionScoring()).Points = 0;
                names.Add(question.Name ?? question.Title);
            }
        }

        return [.. names];
    }

    // The pages are added to a survey its author has set up, so its settings stay as they are. The title is no news: a
    // model has to write one.
    private static void NoteSettings(SurveyDefinition draft, SurveyDefinition added, List<string> notAdded)
    {
        if (!IsSameText(draft.Introduction, added.Introduction))
        {
            notAdded.Add("the introduction");
        }

        if (SaysMore(draft.Presentation, added.Presentation, new SurveyPresentationSettings()))
        {
            notAdded.Add("the presentation settings");
        }

        if (SaysMore(draft.Navigation, added.Navigation, new SurveyNavigationSettings()))
        {
            notAdded.Add("the navigation settings");
        }

        if (SaysMore(draft.Review, added.Review, new SurveyReviewSettings()))
        {
            notAdded.Add("the review settings");
        }

        if (SaysMore(draft.Timing, added.Timing, new SurveyTimingSettings()))
        {
            notAdded.Add("the timing settings");
        }

        if (SaysMore(draft.Properties, added.Properties, new JsonObject()))
        {
            notAdded.Add("the custom properties");
        }
    }

    // The draft's scoring settings, with what the model wrote for those that still have the value a survey starts with.
    private static SurveyScoringSettings Fill(SurveyScoringSettings own, SurveyScoringSettings written)
    {
        var filled = JsonSerializer.SerializeToNode(own).AsObject();
        var unset = JsonSerializer.SerializeToNode(new SurveyScoringSettings()).AsObject();

        foreach (var (name, value) in JsonSerializer.SerializeToNode(written).AsObject())
        {
            if (JsonNode.DeepEquals(filled[name], unset[name]))
            {
                filled[name] = value?.DeepClone();
            }
        }

        return filled.Deserialize<SurveyScoringSettings>();
    }

    // Whether settings the model wrote hold a value that is neither the one a survey starts with nor the draft's.
    private static bool SaysMore<T>(T own, T written, T initial)
    {
        var kept = JsonSerializer.SerializeToNode(own) as JsonObject ?? [];
        var unset = JsonSerializer.SerializeToNode(initial) as JsonObject ?? [];

        return (JsonSerializer.SerializeToNode(written) as JsonObject ?? [])
            .Any(setting => !JsonNode.DeepEquals(setting.Value, unset[setting.Key]) && !JsonNode.DeepEquals(setting.Value, kept[setting.Key]));
    }

    private static bool IsSame(SurveyVariable own, SurveyVariable repeated)
        => string.Equals(own.Name, repeated.Name, StringComparison.OrdinalIgnoreCase)
            && own.Kind == repeated.Kind
            && string.Equals(own.Formula?.Trim() ?? string.Empty, repeated.Formula?.Trim() ?? string.Empty, StringComparison.Ordinal);

    // An ending tells respondents why the survey ends and says how they are counted, so one that only shares its name with
    // the draft's is another one. What the model leaves out is no difference: it may write no more than the name.
    private static bool IsSame(SurveyEnding own, SurveyEnding repeated)
        => !string.IsNullOrEmpty(repeated.Name)
            && string.Equals(own.Name, repeated.Name, StringComparison.OrdinalIgnoreCase)
            && !HasCondition(repeated)
            && MayBe(own, repeated)
            && HasSameTexts(own, repeated);

    private static bool Repeats(SurveyEnding own, SurveyEnding repeated)
        => HasSameTexts(own, repeated)
            && (!HasCondition(repeated) || JsonNode.DeepEquals(JsonSerializer.SerializeToNode(own.Condition), JsonSerializer.SerializeToNode(repeated.Condition)));

    private static bool HasSameTexts(SurveyEnding own, SurveyEnding repeated)
        => IsSameText(own.Title, repeated.Title)
            && IsSameText(own.Message, repeated.Message)
            && IsSameText(own.RedirectUrl, repeated.RedirectUrl);

    // An ending that screens people out is never one that counts them as completed. The other way around says nothing: an
    // ending without an outcome reads as completed.
    private static bool MayBe(SurveyEnding own, SurveyEnding repeated)
        => repeated.Outcome == EndingOutcome.Completed || repeated.Outcome == own.Outcome;

    // A quota with no limit and no rule only names the draft's own.
    private static bool Repeats(SurveyQuota own, SurveyQuota repeated)
        => (repeated.Limit == 0 && ConditionRule.IsEmpty(repeated.Rule))
            || (own.Limit == repeated.Limit
                && own.Action == repeated.Action
                && (string.IsNullOrEmpty(repeated.EndingId) || own.EndingId == repeated.EndingId)
                && ((ConditionRule.IsEmpty(own.Rule) && ConditionRule.IsEmpty(repeated.Rule)) || JsonNode.DeepEquals(JsonSerializer.SerializeToNode(own.Rule), JsonSerializer.SerializeToNode(repeated.Rule))));

    private static bool IsSameText(string own, string repeated)
        => string.IsNullOrWhiteSpace(repeated) || string.Equals(own?.Trim(), repeated.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool LeadsTo(string endingId, SurveyEnding ending)
        => !string.IsNullOrEmpty(endingId) && string.Equals(endingId, ending.Id, StringComparison.Ordinal);

    private static bool HasCondition(SurveyEnding ending)
        => ending.Condition is { } condition && condition.Mode != VisibilityMode.Always;

    private static IEnumerable<Condition> Conditions(ConditionRule rule)
        => rule is null ? [] : (rule.Conditions ?? []).Concat((rule.Groups ?? []).SelectMany(Conditions));
}

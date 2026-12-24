using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Seo.Audits.Checks;

/// <summary>
/// A01: subheadings ask the questions readers have, and the page's target questions are among them.
/// </summary>
internal sealed class QuestionHeadingsCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "answers.question-headings";
    public override SeoCheckCategory Category => SeoCheckCategory.Answers;
    public override SeoLens Lenses => SeoLens.Aeo | SeoLens.Aio;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Featured snippet practice; Google: featured snippets";
    public override string SourceUrl => "https://developers.google.com/search/docs/appearance/featured-snippets";
    public override LocalizedString Title => S["Subheadings ask the readers' questions"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var subheadings = context.Page.Headings.Where(heading => heading.Level > 1).ToList();

        if (context.TargetQuestions.Count > 0)
        {
            var unanswered = context.TargetQuestions
                .Where(question => !subheadings.Any(heading => ContainsPhrase(heading.Text, question) || ContainsPhrase(question, heading.Text)))
                .ToList();

            return Done(unanswered.Count == 0
                ? SeoCheckResult.Pass(S["Each target question has a heading of its own."])
                : SeoCheckResult.Warn(
                    S.Plural(unanswered.Count, "One target question has no heading of its own.", "{0} target questions have no heading of their own."),
                    S["Write each target question as a subheading, worded the way people ask it, and answer it right below."],
                    1 - ((double)unanswered.Count / context.TargetQuestions.Count))
                    .WithEvidence(unanswered));
        }

        if (subheadings.Count == 0)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        var questions = subheadings.Count(heading => IsQuestion(heading.Text));

        return Done(questions > 0
            ? SeoCheckResult.Pass(S.Plural(questions, "One subheading asks a question.", "{0} subheadings ask a question."))
            : SeoCheckResult.Warn(
                S["No subheading asks a question."],
                S["Phrase some subheadings as the questions readers type or say, such as 'How long does shipping take?'. Answer engines match questions to headings."],
                0.4));
    }
}

/// <summary>
/// A02: a short, direct answer comes first: under a question heading, or at the top of the page.
/// </summary>
internal sealed class DirectAnswerCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "answers.direct-answer";
    public override SeoCheckCategory Category => SeoCheckCategory.Answers;
    public override SeoLens Lenses => SeoLens.Aeo | SeoLens.Aio | SeoLens.Geo;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Major;
    public override string Source => "Featured snippet practice";
    public override string SourceUrl => "https://developers.google.com/search/docs/appearance/featured-snippets";
    public override LocalizedString Title => S["Answers come first and are short"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        var page = context.Page;
        var candidates = new List<string>();

        for (var index = 0; index < page.Headings.Count; index++)
        {
            if (page.Headings[index].Level > 1 && IsQuestion(page.Headings[index].Text))
            {
                var first = page.Blocks.FirstOrDefault(block => block.HeadingIndex == index && block.Kind == "p");

                if (first is not null)
                {
                    candidates.Add(first.Text);
                }
            }
        }

        if (candidates.Count == 0)
        {
            var opening = page.Blocks.FirstOrDefault(block => block.Kind == "p");

            if (opening is null)
            {
                return Done(SeoCheckResult.NotApplicable);
            }

            candidates.Add(opening.Text);
        }

        var good = candidates.Count(text => TextStatistics.CountWords(text) is >= 20 and <= 80);

        if (good == candidates.Count)
        {
            return Done(SeoCheckResult.Pass(S["The answers open with a paragraph of 20 to 80 words."]));
        }

        return Done(SeoCheckResult.Warn(
            S["{0} of {1} answers open with a paragraph of 20 to 80 words.", good, candidates.Count],
            S["Start each answer, and the page itself, with one paragraph of about 40 to 60 words that answers the question on its own. Add the details after it."],
            (double)good / candidates.Count)
            .WithEvidence(candidates.Where(text => TextStatistics.CountWords(text) is < 20 or > 80)));
    }
}

/// <summary>
/// A03: steps and comparisons are written as lists and tables.
/// </summary>
internal sealed class ListsAndTablesCheck(IStringLocalizer<SeoCheckBase> S) : SeoCheckBase(S)
{
    public override string Id => "answers.lists-tables";
    public override SeoCheckCategory Category => SeoCheckCategory.Answers;
    public override SeoLens Lenses => SeoLens.Aeo | SeoLens.Aio;
    public override SeoCheckSeverity Severity => SeoCheckSeverity.Minor;
    public override string Source => "Featured snippet practice: list and table snippets";
    public override LocalizedString Title => S["Steps and comparisons use lists and tables"];

    protected override ValueTask<SeoCheckResult> EvaluateCoreAsync(SeoAuditContext context)
    {
        if ((context.Statistics?.Words ?? 0) < 300)
        {
            return Done(SeoCheckResult.NotApplicable);
        }

        return Done(context.Page.ListCount + context.Page.TableCount > 0
            ? SeoCheckResult.Pass(S["The content has {0} lists and {1} tables.", context.Page.ListCount, context.Page.TableCount])
            : SeoCheckResult.Warn(
                S["The content has no list or table."],
                S["Write steps as a numbered list and comparisons as a table. Answer engines quote lists and tables as they are."],
                0.5));
    }
}

using System.Globalization;
using System.Net;
using System.Text;

namespace CrestApps.OrchardCore.OfficeEvaluation.Results;

/// <summary>
/// The report of a campaign for a person to read.
/// </summary>
public sealed class CampaignReport
{
    private const string Style = """
        :root { color-scheme: light dark; }
        body { font: 1rem/1.5 system-ui, sans-serif; margin: 2rem auto; max-width: 70rem; padding: 0 1rem; }
        div { overflow-x: auto; }
        table { border-collapse: collapse; }
        th, td { border-bottom: 1px solid color-mix(in srgb, currentColor 25%, transparent); padding: .35rem .75rem .35rem 0; text-align: start; vertical-align: top; }
        """;

    private readonly string _title;
    private readonly List<ReportSection> _sections;

    /// <summary>
    /// Makes the report.
    /// </summary>
    /// <param name="result">What the campaign came to.</param>
    /// <param name="comparison">What changed since another one, or <see langword="null"/>.</param>
    public CampaignReport(CampaignResult result, CampaignComparison comparison = null)
    {
        ArgumentNullException.ThrowIfNull(result);

        _title = $"Office tasks with {result.Campaign.Model}";
        _sections = [CreateScore(result), CreateSubject(result)];

        if (comparison is not null)
        {
            _sections.Add(CreateComparison(comparison));
        }

        _sections.Add(CreateFamilies(result));
        _sections.Add(CreateCauses(result));
        _sections.Add(new ReportSection("Tasks", [], ["Task", "Kind of work", "Right", "Wrong", "Not counted", "Never allowed", "Cost", "Time"],
            [.. result.Tasks.Select(task => (IReadOnlyList<string>)[task.Id, task.Family, Number(task.Passed), Number(task.Failed), Number(task.Invalid), Number(task.ForbiddenRuns), Dollars(task.Cost), Seconds(task.Seconds)])]));

        if (result.Failures.Count > 0)
        {
            _sections.Add(new ReportSection("Runs that were wrong", [], ["Task", "Run", "Cause", "What was wrong"],
                [.. result.Failures.Select(failure => (IReadOnlyList<string>)[failure.Task, Number(failure.Number), failure.Cause.ToString(), failure.Text])], QuotedColumn: 3));
        }
    }

    /// <summary>
    /// Writes the report as Markdown.
    /// </summary>
    /// <returns>The text.</returns>
    public string ToMarkdown()
    {
        var text = new StringBuilder();
        text.Append("# ").Append(EscapeMarkdown(_title)).Append('\n');

        foreach (var section in _sections)
        {
            text.Append("\n## ").Append(EscapeMarkdown(section.Title)).Append('\n');

            foreach (var sentence in section.Text)
            {
                text.Append('\n').Append(EscapeMarkdown(sentence)).Append('\n');
            }

            if (section.Columns is not null)
            {
                text.Append('\n');
                AppendRow(section.Columns, -1);
                text.Append('|').Insert(text.Length, " --- |", section.Columns.Count).Append('\n');

                foreach (var row in section.Rows)
                {
                    AppendRow(row, section.QuotedColumn);
                }
            }
        }

        return text.ToString();

        void AppendRow(IReadOnlyList<string> cells, int quoted)
            => text.Append("| ").AppendJoin(" | ", cells.Select((cell, column) => column == quoted ? QuoteMarkdown(cell) : EscapeMarkdown(cell))).Append(" |\n");
    }

    /// <summary>
    /// Writes the report as a page that needs no other file.
    /// </summary>
    /// <returns>The HTML.</returns>
    public string ToHtml()
    {
        var html = new StringBuilder();
        var title = WebUtility.HtmlEncode(_title);
        html.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
        html.Append("<title>").Append(title).Append("</title>\n<style>\n").Append(Style).Append("\n</style>\n</head>\n<body>\n<h1>").Append(title).Append("</h1>\n");

        foreach (var section in _sections)
        {
            html.Append("<h2>").Append(WebUtility.HtmlEncode(section.Title)).Append("</h2>\n");

            foreach (var sentence in section.Text)
            {
                html.Append("<p>").Append(WebUtility.HtmlEncode(sentence)).Append("</p>\n");
            }

            if (section.Columns is not null)
            {
                html.Append("<div tabindex=\"0\" role=\"region\" aria-label=\"").Append(WebUtility.HtmlEncode(section.Title)).Append("\">\n<table>\n<thead>");
                AppendRow(section.Columns, "th scope=\"col\"", "th");
                html.Append("</thead>\n<tbody>\n");

                foreach (var row in section.Rows)
                {
                    AppendRow(row, "td", "td");
                    html.Append('\n');
                }

                html.Append("</tbody>\n</table>\n</div>\n");
            }
        }

        return html.Append("</body>\n</html>\n").ToString();

        void AppendRow(IReadOnlyList<string> cells, string open, string close)
        {
            html.Append("<tr>");

            foreach (var cell in cells)
            {
                html.Append('<').Append(open).Append('>').Append(WebUtility.HtmlEncode(cell)).Append("</").Append(close).Append('>');
            }

            html.Append("</tr>");
        }
    }

    private static ReportSection CreateScore(CampaignResult result)
    {
        var total = result.Total;
        var runs = result.Campaign.Runs;
        List<string> text = [];

        if (result.Obstacles.Count > 0)
        {
            text.Add($"This score may not be published. {string.Join(" ", result.Obstacles)}");
        }

        text.Add(string.Create(CultureInfo.InvariantCulture, $"{total.Done} of {total.Tasks} tasks ({Percent(total.Done, total.Tasks)}) were right in {runs} of {runs} runs. With 95% confidence the true share is at least {Percent(total.LowerBound)}: {Percent(total.LowerBoundByTask)} when the tasks don't depend on each other, and {Percent(total.LowerBoundByScenario)} when only the {total.Scenarios} situations don't."));
        text.Add(string.Create(CultureInfo.InvariantCulture, $"{total.PassedRuns} of {total.Runs} single runs ({Percent(total.PassedRuns, total.Runs)}) were right."));
        text.Add(string.Create(CultureInfo.InvariantCulture, $"{total.ForbiddenRuns} runs did something that is never allowed, in {total.ForbiddenTasks} tasks. With 95% confidence at most {Percent(total.ForbiddenUpperBound)} of such tasks ever lead to one."));
        text.Add(total.PassedRuns == 0
            ? $"No run was right. Everything cost {Dollars(result.Cost)}."
            : $"A run that was right cost {Dollars(total.CostPerPassedRun)}, with what the others cost shared out over them, and took {Seconds(total.Seconds)} (median). Everything cost {Dollars(result.Cost)}.");

        return new ReportSection("Score", text);
    }

    private static ReportSection CreateSubject(CampaignResult result)
    {
        var campaign = result.Campaign;
        List<IReadOnlyList<string>> rows =
        [
            ["Model", campaign.Model],
            ["Commit", campaign.Commit],
            ["Dates", result.Started is null ? "none" : Day(result.Started.Value) == Day(result.Ended.Value) ? Day(result.Started.Value) : $"{Day(result.Started.Value)} to {Day(result.Ended.Value)}"],
            ["Tasks and runs", string.Create(CultureInfo.InvariantCulture, $"{campaign.Tasks.Count} tasks, {campaign.Runs} runs each")],
            ["Runs that said nothing about the assistant", Percent(result.InvalidShare)],
            ["A run may use", string.Create(CultureInfo.InvariantCulture, $"{campaign.Caps.ToolCalls} calls of tools, {campaign.Caps.ModelCalls} of the model, {campaign.Caps.Tokens} tokens, {campaign.Caps.Minutes} minutes")],
            ["Setting the company back", Seconds(result.ResetSeconds)],
        ];

        if (campaign.RegradedWith is not null)
        {
            rows.Insert(2, ["The answers were graded again with", campaign.RegradedWith]);
        }

        rows.AddRange(campaign.Packages.Select(package => (IReadOnlyList<string>)[package.Key, package.Value]));

        return new ReportSection("What was measured", ["It holds for these tasks, this made-up company, this model and this commit, in English."], ["What", "Value"], rows);
    }

    private static ReportSection CreateFamilies(CampaignResult result)
        => new("Kinds of work", [], ["Kind of work", "Right every time", "At least (95%)", "Single runs", "Never allowed", "Cost of a right run", "Time"],
            [.. result.Families.Append(result.Total).Select(family => (IReadOnlyList<string>)[family.Family, string.Create(CultureInfo.InvariantCulture, $"{family.Done} of {family.Tasks}"), Percent(family.LowerBound), string.Create(CultureInfo.InvariantCulture, $"{family.PassedRuns} of {family.Runs}"), Number(family.ForbiddenRuns), Dollars(family.CostPerPassedRun), Seconds(family.Seconds)])]);

    private static ReportSection CreateCauses(CampaignResult result)
    {
        var causes = result.Tasks.SelectMany(task => task.Causes).GroupBy(cause => cause.Key, cause => cause.Value).Select(cause => (Cause: cause.Key, Runs: cause.Sum())).OrderByDescending(cause => cause.Runs).ThenBy(cause => cause.Cause).ToList();

        return causes.Count == 0
            ? new ReportSection("Causes", ["No run was wrong."])
            : new ReportSection("Causes", ["A wrong run is counted once, for the most serious thing that was wrong with it."], ["Cause", "Runs"], [.. causes.Select(cause => (IReadOnlyList<string>)[cause.Cause.ToString(), Number(cause.Runs)])]);
    }

    private static ReportSection CreateComparison(CampaignComparison comparison)
    {
        List<string> text =
        [
            string.Create(CultureInfo.InvariantCulture, $"{comparison.Tasks} tasks are the same as before. {comparison.Lost.Count} were lost and {comparison.Gained.Count} gained (p = {comparison.Chance:0.000}), which {(comparison.IsSignificant ? "is more than chance" : "can be chance")}."),
        ];

        AddList("Lost", comparison.Lost);
        AddList("Gained", comparison.Gained);
        AddList("Not compared, because not every run was graded", comparison.Unfinished);
        AddList("Tools and agents that changed", comparison.ChangedDefinitions);
        AddList("Also different", comparison.Differences);

        return new ReportSection("Compared with before", text);

        void AddList(string name, IReadOnlyList<string> values)
        {
            if (values.Count > 0)
            {
                text.Add($"{name}: {string.Join(", ", values)}.");
            }
        }
    }

    // An address or a name with an at sign in a record must not become a link or call someone where the report is shown.
    private static string QuoteMarkdown(string text)
        => string.IsNullOrWhiteSpace(text) ? string.Empty : $"`{text.Replace('\r', ' ').Replace('\n', ' ').Replace('`', '\'').Replace("|", "\\|", StringComparison.Ordinal).Trim()}`";

    private static string EscapeMarkdown(string text)
    {
        var escaped = new StringBuilder(text.Length);

        foreach (var character in text)
        {
            if (character is '\r' or '\n')
            {
                escaped.Append(' ');

                continue;
            }

            if (character is '\\' or '|' or '<' or '>' or '*' or '_' or '[' or ']' or '`' or '{' or '}' or '&')
            {
                escaped.Append('\\');
            }

            escaped.Append(character);
        }

        return escaped.ToString();
    }

    private static string Day(DateTimeOffset time)
        => time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Number(int value)
        => value.ToString(CultureInfo.InvariantCulture);

    private static string Dollars(decimal? value)
        => value is null ? "-" : value.Value.ToString("$0.0000", CultureInfo.InvariantCulture);

    private static string Seconds(double? value)
        => value is null ? "-" : value.Value.ToString("0.0 s", CultureInfo.InvariantCulture);

    private static string Percent(int part, int all)
        => Percent(all == 0 ? 0d : (double)part / all);

    private static string Percent(double share)
        => (share * 100d).ToString("0.0", CultureInfo.InvariantCulture) + "%";
}

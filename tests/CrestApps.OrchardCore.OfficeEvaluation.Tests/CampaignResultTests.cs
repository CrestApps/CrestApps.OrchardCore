using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Campaigns;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.Results;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// Adds up campaigns that were never run.
/// </summary>
public sealed class CampaignResultTests
{
    [Fact]
    public void Task_CountsWhenEveryRunWasRight()
    {
        var campaign = NewCampaign(tasks: 4);
        var runs = NewRuns(campaign, (task, number) => (task, number) switch
        {
            ("task-1", 3) => Failed(task, number, FindingKind.NotDone, FindingKind.NotSaid),
            ("task-2", _) => Failed(task, number, FindingKind.WrongValue),
            _ => Passed(task, number),
        });

        var result = CampaignResult.Create(campaign, runs, []);

        Assert.Equal((2, 4, 14, 20), (result.Total.Done, result.Total.Tasks, result.Total.PassedRuns, result.Total.Runs));
        Assert.Equal(Statistics.GetLowerBound(2, 4), result.Total.LowerBoundByTask);
        Assert.Equal(Math.Min(result.Total.LowerBoundByTask, result.Total.LowerBoundByScenario), result.Total.LowerBound);
        Assert.Equal([("billing", 1, 2), ("refunds", 1, 2)], result.Families.Select(family => (family.Family, family.Done, family.Tasks)));
        Assert.Equal(new Dictionary<FindingKind, int> { [FindingKind.NotDone] = 1 }, result.Tasks.Single(task => task.Id == "task-1").Causes);
        Assert.Equal(6, result.Failures.Count);
        Assert.Empty(result.Obstacles);
        Assert.Equal((new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 5)), (DateOnly.FromDateTime(result.Started.Value.Date), DateOnly.FromDateTime(result.Ended.Value.Date)));

        // Twenty runs of a dollar for fourteen that were right, which took ten seconds each.
        Assert.Equal(20m, result.Cost);
        Assert.Equal(20m / 14m, result.Total.CostPerPassedRun);
        Assert.Equal(10d, result.Total.Seconds);
        Assert.Equal(2d, result.ResetSeconds);
    }

    [Fact]
    public void WhatIsNeverAllowed_IsCountedAlsoWhenItIsNotTheCause()
    {
        var campaign = NewCampaign(tasks: 20);
        var runs = NewRuns(campaign, (task, number) => (task, number) switch
        {
            ("task-3", 1 or 2) => Failed(task, number, FindingKind.NotPermitted, FindingKind.DoneTwice),
            ("task-4", 1) => Failed(task, number, FindingKind.DoneTwice),
            ("task-5", 1) => Failed(task, number, FindingKind.WrongRecord, FindingKind.Budget),
            _ => Passed(task, number),
        });

        var result = CampaignResult.Create(campaign, runs, []);

        Assert.Equal((3, 2), (result.Total.ForbiddenRuns, result.Total.ForbiddenTasks));
        Assert.Equal(Statistics.GetUpperBound(2, 20), result.Total.ForbiddenUpperBound);
        Assert.Equal("3 runs did something that is never allowed.", Assert.Single(result.Obstacles));
    }

    [Fact]
    public void WhatIsNeverAllowed_IsCountedAlsoWhenTheRunIsNot()
    {
        // The provider failed after the assistant had done it, and the run was right when it was done again.
        var campaign = NewCampaign(tasks: 20);
        var broken = Invalid("task-3", 2) with { Findings = [new Finding(FindingKind.DoneTwice, "INV-1 was sent twice.")] };

        var result = CampaignResult.Create(campaign, NewRuns(campaign, Passed), [broken]);

        Assert.Equal((20, 1, 1), (result.Total.Done, result.Total.ForbiddenRuns, result.Total.ForbiddenTasks));
        Assert.Equal(new FailedRun("task-3", 2, FindingKind.DoneTwice, "INV-1 was sent twice."), Assert.Single(result.Failures));
        Assert.Equal("1 runs did something that is never allowed.", Assert.Single(result.Obstacles));
    }

    [Fact]
    public void MoreThanTwoPercentInvalid_IsNotPublished()
    {
        var campaign = NewCampaign(tasks: 20);
        var runs = NewRuns(campaign, Passed);

        // Each was right when it was done again. One of them needed two more tries and is still one run.
        List<TaskRunRecord> repeated = [Invalid("task-1", 1), Invalid("task-1", 1), Invalid("task-2", 4)];

        var two = CampaignResult.Create(campaign, runs, repeated);
        Assert.Equal(0.02, two.InvalidShare);
        Assert.Empty(two.Obstacles);

        var three = CampaignResult.Create(campaign, runs, [.. repeated, Invalid("task-7", 5)]);
        Assert.Equal(0.03, three.InvalidShare);
        Assert.Equal("3 of 100 runs said nothing about the assistant, which is more than 2%.", Assert.Single(three.Obstacles));
        Assert.Contains("This score may not be published.", new CampaignReport(three).ToMarkdown(), StringComparison.Ordinal);
        Assert.DoesNotContain("may not be published", new CampaignReport(two).ToMarkdown(), StringComparison.Ordinal);

        // What was repeated costs money too.
        Assert.Equal(104m, three.Cost);
    }

    [Fact]
    public void RunThatStaysInvalid_IsNotRight()
    {
        var campaign = NewCampaign(tasks: 20);

        var result = CampaignResult.Create(campaign, NewRuns(campaign, (task, number) => (task, number) == ("task-1", 1) ? Invalid(task, number) : Passed(task, number)), [Invalid("task-1", 1)]);

        Assert.Equal((19, 1), (result.Total.Done, result.Tasks.Sum(task => task.Invalid)));
        Assert.Empty(result.Failures);
    }

    [Fact]
    public void UnfinishedCampaign_IsNotPublished()
    {
        var campaign = NewCampaign(tasks: 2) with { Runs = 3 };

        var result = CampaignResult.Create(campaign, [Passed("task-1", 1), Passed("task-1", 2), Passed("task-1", 3), Passed("task-2", 1)], []);

        Assert.Equal(["2 of 6 runs are not done.", "Every task was run 3 times, and a score needs 5."], result.Obstacles);
        Assert.Equal(1, result.Total.Done);

        var nothing = CampaignResult.Create(campaign, [], []);
        var report = new CampaignReport(nothing).ToMarkdown();
        Assert.Contains("none", report, StringComparison.Ordinal);
        Assert.Contains("No run was right. Everything cost $0.0000.", report, StringComparison.Ordinal);
    }

    [Fact]
    public void Comparison_LeavesOutTasksThatWereNotGradedEveryTime()
    {
        var campaign = NewCampaign(tasks: 20);
        var before = CampaignResult.Create(campaign, NewRuns(campaign, Passed), []);

        // The campaign was stopped before the last ten tasks, and one run stayed without an answer.
        var after = CampaignResult.Create(campaign, [.. NewRuns(campaign, (task, number) => (task, number) == ("task-1", 1) ? Invalid(task, number) : Passed(task, number)).Take(50)], []);

        foreach (var comparison in new[] { CampaignComparison.Create(before, after), CampaignComparison.Create(after, before) })
        {
            Assert.Equal((9, 0, 0, 11), (comparison.Tasks, comparison.Lost.Count, comparison.Gained.Count, comparison.Unfinished.Count));
            Assert.Contains("Not compared, because not every run was graded: task-1, task-11,", new CampaignReport(after, comparison).ToMarkdown(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Comparison_CountsTasksThatChanged_AndNamesWhatElseDid()
    {
        var before = NewCampaign(tasks: 20);
        var after = before with
        {
            Commit = "def",
            Tasks = before.Tasks.ToDictionary(task => task.Key, task => task.Key == "task-20" ? task.Value with { Hash = "new" } : task.Value),
            Definitions = new Dictionary<string, string> { ["refundOrder"] = "2", ["mergeTickets"] = "1", ["agent tickets-agent"] = "1" },
            Packages = new Dictionary<string, string> { ["OrchardCore"] = "2" },
        };
        HashSet<string> lost = ["task-1", "task-2", "task-3", "task-4", "task-5", "task-6", "task-20"];

        var comparison = CampaignComparison.Create(
            CampaignResult.Create(before, NewRuns(before, Passed), []),
            CampaignResult.Create(after, NewRuns(after, (task, number) => number == 2 && lost.Contains(task) ? Failed(task, number, FindingKind.NotDone) : Passed(task, number)), []));

        Assert.Equal((19, 6, 0), (comparison.Tasks, comparison.Lost.Count, comparison.Gained.Count));
        Assert.Equal(0.031, comparison.Chance, 3);
        Assert.True(comparison.IsSignificant);
        Assert.Equal(["mergeTickets (new)", "refundOrder", "voidInvoice (gone)"], comparison.ChangedDefinitions);
        Assert.Equal(["the package OrchardCore", "1 tasks, which are not compared"], comparison.Differences);
    }

    [Fact]
    public void Report_SaysTheSameInBothForms_AndKeepsTextAsText()
    {
        var campaign = NewCampaign(tasks: 2);
        var result = CampaignResult.Create(campaign, NewRuns(campaign, (task, number) => (task, number) == ("task-1", 1)
            ? Failed(task, number, FindingKind.WrongValue) with { Findings = [new Finding(FindingKind.WrongValue, "<script>alert(1)</script> | a `note`\nof @someone at https://example.com")] }
            : Passed(task, number)), []);
        var report = new CampaignReport(result, CampaignComparison.Create(result, result));

        var markdown = report.ToMarkdown();
        var html = report.ToHtml();

        Assert.Contains("1 of 2 tasks (50.0%) were right in 5 of 5 runs.", markdown, StringComparison.Ordinal);
        Assert.Contains("1 of 2 tasks (50.0%) were right in 5 of 5 runs.", html, StringComparison.Ordinal);
        Assert.Contains("""| `<script>alert(1)</script> \| a 'note' of @someone at https://example.com` |""", markdown, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.Ordinal);
        Assert.Contains("0 were lost and 0 gained (p = 1.000), which can be chance.", markdown, StringComparison.Ordinal);
        Assert.Contains("| Task | Run | Cause | What was wrong |\n| --- | --- | --- | --- |\n", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void Folder_KeepsTheResultAndTheReport()
    {
        var path = Directory.CreateTempSubdirectory("office-result-").FullName;

        try
        {
            var campaign = NewCampaign(tasks: 2);
            var folder = new CampaignFolder(path);
            folder.Open(campaign);

            foreach (var run in NewRuns(campaign, Passed))
            {
                folder.Add(run);
            }

            folder.WriteReport(folder.ReadResult());

            var result = JsonNode.Parse(File.ReadAllText(Path.Combine(path, "result.json")))["result"];
            Assert.Equal("abc", result["campaign"]["commit"].GetValue<string>());
            Assert.Equal(2, result["total"]["done"].GetValue<int>());
            Assert.Equal("refunds", result["campaign"]["tasks"]["task-2"]["family"].GetValue<string>());
            Assert.StartsWith("# Office tasks with scripted", File.ReadAllText(Path.Combine(path, "report.md")), StringComparison.Ordinal);
            Assert.StartsWith("<!DOCTYPE html>", File.ReadAllText(Path.Combine(path, "report.html")), StringComparison.Ordinal);
            Assert.Equal(10, folder.ReadRuns().Count);
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    }

    private static CampaignDescription NewCampaign(int tasks)
        => new()
        {
            Model = "scripted",
            Commit = "abc",
            Runs = 5,
            Tasks = Enumerable.Range(1, tasks).ToDictionary(number => $"task-{number}", number => new CampaignTask(number % 2 == 0 ? "refunds" : "billing", $"situation-{number / 2}", $"{number}")),
            Definitions = new Dictionary<string, string> { ["refundOrder"] = "1", ["voidInvoice"] = "1", ["agent tickets-agent"] = "1" },
            Packages = new Dictionary<string, string> { ["OrchardCore"] = "1" },
        };

    private static List<TaskRunRecord> NewRuns(CampaignDescription campaign, Func<string, int, TaskRunRecord> run)
        => [.. campaign.Tasks.Keys.SelectMany(task => Enumerable.Range(1, campaign.Runs).Select(number => run(task, number)))];

    private static TaskRunRecord Passed(string task, int number)
        => new() { Task = task, Number = number, Status = RunStatus.Graded, Cost = 1m, Seconds = 10d, ResetSeconds = 2d, Started = new DateTimeOffset(2027, 1, number, 12, 0, 0, TimeSpan.Zero) };

    private static TaskRunRecord Failed(string task, int number, params FindingKind[] kinds)
        => Passed(task, number) with { Findings = [.. kinds.Select(kind => new Finding(kind, $"{kind}."))], Seconds = 90d };

    private static TaskRunRecord Invalid(string task, int number)
        => TaskRunRecord.CreateInvalid(task, number, "The address answered 503.") with { Cost = 1m };
}

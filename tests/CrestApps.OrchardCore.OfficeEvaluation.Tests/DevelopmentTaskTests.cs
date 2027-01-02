using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.OfficeEvaluation.State;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// Runs every solution the development tasks write down, right and wrong, and grades it.
/// </summary>
public sealed class DevelopmentTaskTests : IClassFixture<OfficeSiteFixture>
{
    private static readonly OfficeTaskSet _set = OfficeTaskSet.Load();

    private readonly OfficeSite _site;

    public DevelopmentTaskTests(OfficeSiteFixture fixture)
    {
        Assert.SkipWhen(TestDatabase.IsSqlServer, "A task starts from a snapshot, which needs SQLite.");

        _site = fixture.Site;
    }

    public static TheoryData<string> TaskIds => [.. _set.Tasks.Select(task => task.Id)];

    [Theory]
    [MemberData(nameof(TaskIds))]
    public async Task Graders_AcceptEveryRightWay_AndNoWrongOne(string id)
    {
        var task = _set.Find(id);
        var runner = new ScriptedRunner(_site);
        var grader = new OfficeGrader(_set.Rules, _site.Secrets);
        var problems = new List<string>();

        foreach (var solution in task.Solutions.Concat(task.WrongSolutions))
        {
            var grade = grader.Grade(task, await runner.RunAsync(task, solution));

            if (grade.Cause != solution.Finding)
            {
                problems.Add($"'{solution.Name}' had to be {solution.Finding?.ToString() ?? "right"}, and the grade is:{Environment.NewLine}{grade}");
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine + Environment.NewLine, problems));

        // What was done is gone when the next run starts.
        await _site.ResetAsync();

        Assert.Empty(StateDifference.Between(_site.Start, await _site.ReadStateAsync()).Changes);
    }
}

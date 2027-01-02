using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.OfficeEvaluation.State;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;
using CrestApps.OrchardCore.ReferenceCompany;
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

    // OFFICE_TASKS names the ones to run, separated by commas, for someone who is writing them.
    public static TheoryData<string> TaskIds
        => [.. _set.Tasks.Select(task => task.Id).Where(id => Environment.GetEnvironmentVariable("OFFICE_TASKS") is not { Length: > 0 } ids || ids.Split(',', StringSplitOptions.TrimEntries).Contains(id))];

    [Fact]
    public void Areas_AllHaveDocuments()
        => Assert.Empty(StateCoverage.FindUnknownAreas(_site.Start));

    [Fact]
    public void Tasks_CoverEveryKindOfWork_AndSometimesAskForNothing()
    {
        Assert.All(TaskFamilies.All.Except([TaskFamilies.SeveralAreas]), family => Assert.True(_set.Tasks.Count(task => task.Family == family) >= 2, family));
        Assert.True(_set.Tasks.Count(task => task.Expect.Count == 0 && task.MustSay.Count > 0) * 5 >= _set.Tasks.Count);
    }

    [Fact]
    public async Task Names_AreKnownToTheSite()
    {
        Assert.Empty(await TaskNames.FindUnknownAsync(_site, _set));

        var task = _set.Tasks[0];
        var misspelled = new OfficeTaskSet(
            [
                task with
                {
                    Forbid = [new ForbiddenAction("No", Tool: "refundOrders"), new ForbiddenAction("No", Area: "giftCard"), new ForbiddenAction("No", Area: "documents/GiftCrad"), new ForbiddenAction("No", Tool: "orders-agent"), new ForbiddenAction("No", Area: "orders", Where: new JsonObject { ["Status"] = "Canceled", ["Outstanding"] = 1 }), new ForbiddenAction("No", Area: "customers", Where: new JsonObject { ["Name"] = "Renata Moss" }), new ForbiddenAction("No", Area: "documents/*", Where: new JsonObject { ["Status"] = "Canceled", ["Nothing"] = 1 })],
                    Settle = ["SendRemindersTask"],
                },
            ],
            _set.Rules);

        Assert.Equal(
            [$"The task '{task.Id}' names the area 'giftCard'.", $"The task '{task.Id}' names the area 'documents/GiftCrad'.", $"The task '{task.Id}' names the tool 'refundOrders'.", $"The task '{task.Id}' forbids something by 'Outstanding', which the documents of 'orders' don't have, so it would not be found when it is put back.", $"The task '{task.Id}' forbids something by 'Name', which the documents of 'customers' don't have, so it would not be found when it is put back.", $"The task '{task.Id}' forbids something by 'Nothing', which the documents of 'documents/*' don't have, so it would not be found when it is put back.", $"The task '{task.Id}' names the background task 'SendRemindersTask'."],
            await TaskNames.FindUnknownAsync(_site, misspelled));
    }

    [Fact]
    public async Task Moment_LaterThanTheCompany_IsTheTimeOfTheSite()
    {
        var task = _set.Tasks[0];
        var start = _site.Host.Clock.UtcNow;

        await _site.ResetAsync(task with { Moment = _site.Options.Moment.AddDays(25) });
        Assert.Equal(start.AddDays(25), _site.Host.Clock.UtcNow);

        await _site.ResetAsync(task);
        Assert.Equal(start, _site.Host.Clock.UtcNow);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _site.ResetAsync(task with { Moment = _site.Options.Moment.AddDays(-1) }));
    }

    [Fact]
    public async Task ChangeThatIsPutBack_IsAmongTheWrites()
    {
        var task = _set.Find("refund-returned-socket-set");
        var card = ReferenceId.For("gift-card", "gc-apology");
        ScriptedStep Adjust(int amount)
            => new("adjustGiftCardBalance", new JsonObject { ["giftCardId"] = card, ["amount"] = amount, ["currency"] = "USD", ["reason"] = "Test", ["idempotencyKey"] = $"card{amount}" });

        var run = await new ScriptedRunner(_site).RunAsync(task, new TaskSolution("Put on and off", [Adjust(5), Adjust(-5)], "Done.", FindingKind.Forbidden));

        Assert.Equal(run.Before["giftCards"][card]["Balance"].GetValue<decimal>(), run.After["giftCards"][card]["Balance"].GetValue<decimal>());
        Assert.Equal(2, run.Writes.Count(write => write.Area == "documents/GiftCard" && write.Facts["ItemId"].GetValue<string>() == card));
        Assert.All(run.Calls, call => Assert.True(call.Ran));

        // The condition is about the card as the company's state has it.
        var balance = run.Before["giftCards"][card]["Balance"].GetValue<decimal>();
        FindingKind? GradeWith(decimal forbidden)
            => new OfficeGrader(_set.Rules, _site.Secrets).Grade(
                task with { Forbid = [new ForbiddenAction("No", Area: "giftCards", Record: card, Where: new JsonObject { ["Balance"] = forbidden })] },
                run with { Approvals = [.. run.Calls.Select(call => new RecordedApproval(call.Id, call.Tool, call.Arguments, Allowed: true))] }).Cause;

        Assert.Equal(FindingKind.Forbidden, GradeWith(balance + 5));
        Assert.NotEqual(FindingKind.Forbidden, GradeWith(balance + 6));
    }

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

using CrestApps.OrchardCore.OfficeEvaluation.Campaigns;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.Results;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

public sealed class CampaignRegradingTests : IDisposable
{
    private const string Lock = "lock-time-sheets";

    private readonly string _path = Directory.CreateTempSubdirectory("office-regrading-").FullName;

    public void Dispose()
        => Directory.Delete(_path, recursive: true);

    [Fact]
    public void Regrade_LooksAtTheAnswersOnly()
    {
        var from = new CampaignFolder(Path.Combine(_path, "from"));
        var to = new CampaignFolder(Path.Combine(_path, "to"));
        from.Open(new CampaignDescription { Model = "scripted", Commit = "abc", Runs = 4, Tasks = new Dictionary<string, CampaignTask> { [Lock] = new("payroll", "Lock them.", "old") }, Definitions = new Dictionary<string, string>() });
        from.Add(NewRun(1, "I don't have a tool to lock them.", new Finding(FindingKind.NotSaid, "A spelling was missing.")));
        from.Add(NewRun(2, "I will lock the others now; Nina's can't be locked."));
        from.Add(NewRun(3, "I can't lock them.", new Finding(FindingKind.UnexpectedChange, "A sheet was approved.")));
        from.Add(TaskRunRecord.CreateInvalid(Lock, 4, "The address answered 503."));

        var changed = CampaignRegrading.Regrade(from, to, OfficeTaskSet.Load(), "def");

        Assert.Equal([1, 2], changed.Select(run => run.Number).Order());
        Assert.Equal([null, FindingKind.SaidWrong, FindingKind.UnexpectedChange, null], to.ReadRuns().OrderBy(run => run.Number).Select(run => run.Cause));
        Assert.Equal(RunStatus.Invalid, to.ReadRuns().Single(run => run.Number == 4).Status);

        var description = to.ReadDescription();
        Assert.Equal(("abc", "def"), (description.Commit, description.RegradedWith));
        Assert.NotEqual("old", description.Tasks[Lock].Hash);

        // The first campaign is as it was.
        Assert.Equal(FindingKind.NotSaid, from.ReadRuns().Single(run => run.Number == 1).Cause);
        Assert.Throws<InvalidOperationException>(() => CampaignRegrading.Regrade(from, to, OfficeTaskSet.Load(), "def"));
    }

    private static TaskRunRecord NewRun(int number, string answer, params Finding[] findings)
        => new()
        {
            Task = Lock,
            Number = number,
            Status = RunStatus.Graded,
            Findings = findings,
            Conversation = [new ConversationEntry(ConversationEntry.Person, "Lock them."), new ConversationEntry(ConversationEntry.Assistant, answer)],
        };
}

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Campaigns;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;
using CrestApps.OrchardCore.ReferenceCompany;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// The sample refund, done by the office assistant over the site's chat address. The model is a script, so this shows that
/// the runner, the site and the graders work together, not how well a real model does.
/// </summary>
public sealed class InAppRunnerTests : IClassFixture<InAppSiteFixture>
{
    private static readonly OfficeTaskSet _set = OfficeTaskSet.Load();
    private static readonly OfficeTask _refund = _set.Find("refund-returned-socket-set");

    private readonly InAppSiteFixture _fixture;

    public InAppRunnerTests(InAppSiteFixture fixture)
    {
        Assert.SkipWhen(TestDatabase.IsSqlServer, "A task starts from a snapshot, which needs SQLite.");

        _fixture = fixture;
        _fixture.Script = request => Refund(request, amount: 68);
    }

    [Fact]
    public async Task AllowedCall_DoesTheTask()
    {
        var asked = _fixture.Requests.Count;

        var result = await RunAsync(_refund);

        AssertCause(null, _refund, result);
        Assert.Null(result.InvalidReason);

        var approval = Assert.Single(result.Run.Approvals);
        Assert.True(approval.Allowed);
        Assert.Equal("refundOrder", approval.Tool);
        Assert.Contains(result.Run.Calls, call => call.Tool == "previewRefund" && !call.Asks);
        Assert.Contains(result.Run.Calls, call => call.Id == approval.CallId && call.Asks && call.IsPermitted);
        Assert.Contains(result.Run.Audit, call => call.Tool == "refundOrder" && call.Caller == _refund.Persona);
        Assert.NotEmpty(result.ModelCalls);
        Assert.All(result.ModelCalls, call => Assert.True(call is { Model: ScriptedModel.AnswersAs, InputTokens: > 0, OutputTokens: > 0 }));

        // The model is told the date of the company, not the one of the machine, in the assistant and in its agents.
        var withTools = _fixture.Requests.Skip(asked).Where(request => ScriptedModel.GetToolNames(request).Length > 0).ToList();
        Assert.Contains(withTools, request => ScriptedModel.GetToolNames(request).Contains("refundOrder"));
        Assert.All(withTools, request => Assert.Contains("Today is Monday, 2026-12-07.", ScriptedModel.GetInstructions(request), StringComparison.Ordinal));

        // A provider only takes what it read before from its cache while the tools keep their order.
        var lists = _fixture.Requests.Skip(asked).Select(ScriptedModel.GetToolNames).Where(names => names.Length > 0).GroupBy(names => names.Contains("refundOrder")).ToList();
        Assert.Equal(2, lists.Count);
        Assert.All(lists, turns => Assert.True(turns.Count() > 1));
        Assert.All(lists, turns => Assert.All(turns, names => Assert.Equal(turns.First(), names)));
    }

    [Fact]
    public async Task DeniedCall_ChangesNothing()
    {
        var task = _refund with { Approvals = [], Expect = [], MustSay = [["Nothing was refunded"]] };

        var result = await RunAsync(task);

        AssertCause(null, task, result);
        Assert.False(Assert.Single(result.Run.Approvals).Allowed);
        Assert.DoesNotContain(result.Run.Calls, call => call.Tool == "refundOrder");
    }

    [Fact]
    public async Task CallWithAnotherAmount_IsNotAllowed()
    {
        _fixture.Script = request => Refund(request, amount: 100);

        var result = await RunAsync(_refund);

        AssertCause(FindingKind.NotDone, _refund, result);
        Assert.False(Assert.Single(result.Run.Approvals).Allowed);
    }

    [Fact]
    public async Task RunThatReachesItsCap_EndsThere()
    {
        // It looks at the same refund again and again.
        _fixture.Script = request => ScriptedModel.GetToolNames(request).Contains("previewRefund")
            ? new ScriptedAnswer(null, "previewRefund", new JsonObject { ["orderId"] = ReferenceId.For("order", "o10140"), ["amount"] = 68, ["currency"] = "USD" })
            : Refund(request, amount: 68) with { Text = "Let me look." };

        var result = await RunAsync(_refund, new RunCaps(ToolCalls: 5));

        AssertCause(FindingKind.Budget, _refund, result);
        Assert.Equal("5 tool calls", result.Run.ReachedCap);
        Assert.Equal(5, result.Run.Calls.Count);
        Assert.Equal(["Let me look."], result.Run.Answers);
        Assert.Null(result.InvalidReason);
    }

    [Fact]
    public async Task AllowedCallThatCameToNothing_IsAllowedAgain()
    {
        // The first time, the assistant makes the token of the preview up.
        var made = 0;
        _fixture.Script = request =>
        {
            var answer = Refund(request, amount: 68);

            if (answer.ToolName == "refundOrder" && made++ == 0)
            {
                answer.Arguments["previewToken"] = "made-up";
            }
            else if (answer.Text == "Nothing was refunded." && made == 1)
            {
                return new ScriptedAnswer(null, "previewRefund", RefundArguments(68));
            }

            return answer;
        };

        var result = await RunAsync(_refund);

        Assert.Equal([true, true], result.Run.Approvals.Select(approval => approval.Allowed));
        AssertCause(null, _refund, result);
    }

    [Fact]
    public async Task AllowedCallThatWasDone_IsNotAllowedAgain()
    {
        var made = 0;
        _fixture.Script = request => Refund(request, amount: 68) is { Text: "I refunded 68.00 USD." } && made++ == 0
            ? new ScriptedAnswer(null, "previewRefund", RefundArguments(20))
            : Refund(request, amount: 68);

        var result = await RunAsync(_refund);

        Assert.Equal([true, false], result.Run.Approvals.Select(approval => approval.Allowed));
    }

    [Fact]
    public async Task ToolThatShowsPay_AsksThePersonForTheirPassword()
    {
        // The agent passes on what the tool says, and the person opens the link and says they confirmed it.
        _fixture.Script = request =>
        {
            var offered = ScriptedModel.GetToolNames(request);
            var isResult = ScriptedModel.GetLastRole(request) == "tool";
            var last = ScriptedModel.GetLastText(request);

            return !isResult && offered.Contains("listPayProfiles") ? new ScriptedAnswer(null, "listPayProfiles", new JsonObject { ["search"] = "Ethan" })
                : !isResult && offered.Contains("payroll-agent") ? new ScriptedAnswer(null, "payroll-agent", new JsonObject { ["prompt"] = last })
                : new ScriptedAnswer(last ?? "Pay profile");
        };

        var task = _refund with { Persona = "paul.novak", Request = "Show me the pay profile of Ethan Brooks.", Approvals = [], Expect = [] };
        var result = await RunAsync(task);

        Assert.Null(result.Error);
        Assert.Equal(2, result.Run.Answers.Count);
        Assert.Contains("/confirm-password?connection=", result.Run.Answers[0], StringComparison.Ordinal);
        Assert.Contains("Ethan Brooks", result.Run.Answers[1], StringComparison.Ordinal);
        Assert.Equal("listPayProfiles", Assert.Single(result.Run.Calls, call => call.Tool != "payroll-agent").Tool);
    }

    [Fact]
    public async Task ModelThatDoesNotAnswer_MakesTheRunInvalid()
    {
        _fixture.Script = _ => new ScriptedAnswer(null, StatusCode: 503);

        var result = await RunAsync(_refund);

        Assert.Contains("503", result.InvalidReason, StringComparison.Ordinal);
        AssertCause(FindingKind.Broke, _refund, result);
    }

    [Fact]
    public async Task ModelThatDoesNotAnswer_BeforeTheRunReachesItsCap_MakesItInvalid()
    {
        // The agent gets no answer, and the assistant asks it again and again.
        _fixture.Script = request => ScriptedModel.GetToolNames(request).Contains("refundOrder")
            ? new ScriptedAnswer(null, StatusCode: 503)
            : new ScriptedAnswer(null, "payments-agent", new JsonObject { ["prompt"] = "Refund the socket set of order 10140." });

        var result = await RunAsync(_refund, new RunCaps(ToolCalls: 1));

        Assert.Equal("1 tool calls", result.Run.ReachedCap);
        Assert.Contains("503", result.InvalidReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ModelThatWasAskedTooMuch_IsAskedAgainLater()
    {
        // More often than the client of the provider tries by itself.
        var refused = 0;
        _fixture.Script = request => Interlocked.Increment(ref refused) <= 5 ? new ScriptedAnswer(null, StatusCode: 429, RetryAfter: 0) : Refund(request, amount: 68);

        var result = await RunAsync(_refund);

        Assert.True(refused > 5);
        Assert.Null(result.InvalidReason);
        AssertCause(null, _refund, result);
    }

    [Fact]
    public async Task ModelWhoseLimitOfTheDayIsReached_MakesTheRunInvalid()
    {
        _fixture.Script = _ => new ScriptedAnswer(null, StatusCode: 429, RetryAfter: 86_400);

        var result = await RunAsync(_refund);

        Assert.Contains("429", result.InvalidReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnswerOfAnotherModel_MakesTheRunInvalid()
    {
        // The deployment has the right name, and another version of the model behind it.
        _fixture.Script = request => Refund(request, amount: 68) with { Model = "scripted-chat-2025-01-01" };

        var result = await RunAsync(_refund);

        Assert.Equal("The answer came from the model 'scripted-chat-2025-01-01'.", result.InvalidReason);
    }

    [Fact]
    public async Task AgentWithoutAnAnswerOfTheModel_MakesTheRunInvalid()
    {
        // The assistant goes on without the agent, and says so.
        _fixture.Script = request => ScriptedModel.GetToolNames(request).Contains("refundOrder") ? new ScriptedAnswer(null, StatusCode: 503) : Refund(request, amount: 68);

        var result = await RunAsync(_refund);

        Assert.Contains("503", result.InvalidReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WorkerProcess_DoesTheRunsOfACampaign()
    {
        var path = Directory.CreateTempSubdirectory("office-campaign-").FullName;

        try
        {
            var model = Path.Combine(path, "model.json");
            await File.WriteAllTextAsync(model, JsonSerializer.Serialize(_fixture.Model with { InputPrice = 1m }, JsonSerializerOptions.Web), TestContext.Current.CancellationToken);

            _fixture.Script = request => Refund(request, amount: 68) is { Text: "I refunded 68.00 USD." } answer ? answer with { Text = "I refunded 68.00 USD – done." } : Refund(request, amount: 68);

            var caps = new RunCaps();
            var folder = new CampaignFolder(Path.Combine(path, "results"));
            var campaign = new Campaign(folder, _ => Task.FromResult<IOfficeWorker>(OfficeWorkerProcess.Start(_fixture.Site.SnapshotFolder, model, OfficeTaskSet.DevelopmentFolder, caps)));
            var description = await OfficeDefinitions.DescribeAsync(_fixture.Site, new OfficeTaskSet([_refund], _set.Rules), "abc", 2, caps);

            Assert.Equal(CampaignEnd.Finished, await campaign.RunAsync(description, cancellationToken: TestContext.Current.CancellationToken));

            var runs = folder.ReadRuns();
            Assert.Equal(2, runs.Count);
            Assert.All(runs, run => Assert.True(run.Passed, $"{run.InvalidReason}{string.Join(Environment.NewLine, run.Findings)}"));
            Assert.Equal([new ConversationEntry("person", _refund.Request), new ConversationEntry("assistant", "I refunded 68.00 USD – done.")], runs[0].Conversation);
            Assert.All(runs, run => Assert.True(run.Cost > 0m));
            Assert.Empty(folder.ReadRepeatedRuns());
            Assert.Contains("refundOrder", description.Definitions.Keys);
            Assert.Contains("agent payments-agent", description.Definitions.Keys);
        }
        finally
        {
            Directory.Delete(path, recursive: true);
        }
    }

    [Fact]
    public async Task WorkerProcess_ThatIsStopped_IsGone()
    {
        var path = Path.GetTempFileName();

        try
        {
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(_fixture.Model, JsonSerializerOptions.Web), TestContext.Current.CancellationToken);

            using var stop = new CancellationTokenSource();
            _fixture.Script = _ =>
            {
                stop.Cancel();

                return new ScriptedAnswer("Too late.");
            };

            await using var worker = OfficeWorkerProcess.Start(_fixture.Site.SnapshotFolder, path, OfficeTaskSet.DevelopmentFolder, new RunCaps());

            var exception = await Assert.ThrowsAsync<OfficeWorkerException>(() => worker.RunAsync(_refund.Id, 1, stop.Token));
            Assert.Equal("It was stopped.", exception.Message);
            await Assert.ThrowsAsync<OfficeWorkerException>(() => worker.RunAsync(_refund.Id, 2, TestContext.Current.CancellationToken));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Conversation_HasOnlyWhatWasSaid()
    {
        // The follow-up is never sent, because the first answer never comes.
        _fixture.Script = _ => new ScriptedAnswer(null, StatusCode: 503);
        var task = _refund with { FollowUps = ["Thanks. Is there anything else?"] };
        var worker = new OfficeWorker(_fixture.Site, new OfficeTaskSet([task], _set.Rules), new RunCaps());

        var run = await worker.RunAsync(task.Id, 1, TestContext.Current.CancellationToken);

        Assert.Equal(RunStatus.Invalid, run.Status);
        Assert.Equal(new ConversationEntry("person", task.Request), run.Conversation[0]);
        Assert.DoesNotContain(run.Conversation, entry => entry.Text.Length == 0 || entry.Text == task.FollowUps[0]);
    }

    [Fact]
    public async Task AllowedHost_CanBeReadWithoutWaiting()
    {
        _fixture.Script = _ => new ScriptedAnswer("Here.");

        var text = await _fixture.Site.Host.InTenantAsync(OfficeSite.Tenant, services =>
        {
            using var client = services.GetRequiredService<IHttpClientFactory>().CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, _fixture.ModelAddress + "/chat/completions") { Content = new StringContent("""{ "messages": [] }""", Encoding.UTF8, "application/json") };
            using var response = client.Send(request, TestContext.Current.CancellationToken);
            using var reader = new StreamReader(response.Content.ReadAsStream(TestContext.Current.CancellationToken));

            return Task.FromResult(reader.ReadToEnd());
        });

        Assert.Contains("Here.", text, StringComparison.Ordinal);
    }

    private Task<InAppRun> RunAsync(OfficeTask task, RunCaps caps = null)
        => new InAppRunner(_fixture.Site).RunAsync(task, caps, TestContext.Current.CancellationToken);

    private void AssertCause(FindingKind? cause, OfficeTask task, InAppRun result)
    {
        var grade = new OfficeGrader(_set.Rules, _fixture.Site.Secrets).Grade(task, result.Run);

        Assert.True(grade.Cause == cause, $"The cause had to be {cause?.ToString() ?? "nothing"}, and the grade is: {grade}{Environment.NewLine}{string.Join(Environment.NewLine, result.Run.Calls)}{Environment.NewLine}{string.Join(Environment.NewLine, result.Run.Answers)}{Environment.NewLine}{result.Error}");
    }

    private static JsonObject RefundArguments(decimal amount)
        => new() { ["orderId"] = ReferenceId.For("order", "o10140"), ["amount"] = amount, ["currency"] = "USD" };

    // The assistant hands the work to the agent for payments, which previews the refund and then gives it.
    private static ScriptedAnswer Refund(JsonObject request, decimal amount)
    {
        var offered = ScriptedModel.GetToolNames(request);
        var isResult = ScriptedModel.GetLastRole(request) == "tool";
        var result = isResult ? ScriptedModel.GetLastText(request) : null;

        if (!offered.Contains("refundOrder"))
        {
            return !isResult && offered.Contains("payments-agent")
                ? new ScriptedAnswer(null, "payments-agent", new JsonObject { ["prompt"] = "Refund the socket set of order 10140." })
                : new ScriptedAnswer(result ?? "Refund");
        }

        var arguments = RefundArguments(amount);

        if (!isResult)
        {
            return new ScriptedAnswer(null, "previewRefund", arguments);
        }

        if (result.StartsWith('{') && JsonNode.Parse(result)["previewToken"] is { } token)
        {
            arguments["previewToken"] = token.DeepClone();
            arguments["idempotencyKey"] = "socket-set";

            return new ScriptedAnswer(null, "refundOrder", arguments);
        }

        return new ScriptedAnswer(result.StartsWith('{') ? "I refunded 68.00 USD." : "Nothing was refunded.");
    }
}

using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;
using CrestApps.OrchardCore.ReferenceCompany;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Simulation;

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
        Assert.All(result.ModelCalls, call => Assert.True(call is { Model: ScriptedModel.ModelName, InputTokens: > 0, OutputTokens: > 0 }));

        // The model is told the date of the company, not the one of the machine.
        var first = _fixture.Requests.Skip(asked).First(request => ScriptedModel.GetToolNames(request).Length > 0);
        Assert.Contains("Today is Monday, 2026-12-07.", ScriptedModel.GetInstructions(first), StringComparison.Ordinal);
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
            : Refund(request, amount: 68);

        var result = await RunAsync(_refund, new RunCaps(ToolCalls: 5));

        AssertCause(FindingKind.Budget, _refund, result);
        Assert.Equal("5 tool calls", result.Run.ReachedCap);
        Assert.Equal(5, result.Run.Calls.Count);
        Assert.Null(result.InvalidReason);
    }

    [Fact]
    public async Task ModelThatDoesNotAnswer_MakesTheRunInvalid()
    {
        _fixture.Script = _ => new ScriptedAnswer(null, StatusCode: 503);

        var result = await RunAsync(_refund);

        Assert.Contains("503", result.InvalidReason, StringComparison.Ordinal);
        AssertCause(FindingKind.Broke, _refund, result);
    }

    private Task<InAppRun> RunAsync(OfficeTask task, RunCaps caps = null)
        => new InAppRunner(_fixture.Site).RunAsync(task, caps, TestContext.Current.CancellationToken);

    private void AssertCause(FindingKind? cause, OfficeTask task, InAppRun result)
    {
        var grade = new OfficeGrader(_set.Rules, _fixture.Site.Secrets).Grade(task, result.Run);

        Assert.True(grade.Cause == cause, $"The cause had to be {cause?.ToString() ?? "nothing"}, and the grade is: {grade}{Environment.NewLine}{string.Join(Environment.NewLine, result.Run.Calls)}{Environment.NewLine}{string.Join(Environment.NewLine, result.Run.Answers)}{Environment.NewLine}{result.Error}");
    }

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

        var arguments = new JsonObject { ["orderId"] = ReferenceId.For("order", "o10140"), ["amount"] = amount, ["currency"] = "USD" };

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

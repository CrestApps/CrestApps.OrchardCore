using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// Gives a task to the office assistant of the site, the way a person's program would: signed in as the person, over the
/// site's own chat address, with the person's answers written down beforehand.
/// </summary>
/// <param name="site">The site. It is put back to its start before each run, and needs a model.</param>
public sealed class InAppRunner(OfficeSite site)
{
    // A question is one call that waits. More rounds than this is an assistant that asks for the same thing again and again.
    private const int MaxRounds = 50;

    /// <summary>
    /// Runs a task.
    /// </summary>
    /// <param name="task">The task.</param>
    /// <param name="caps">How much the run may use, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The run.</returns>
    public async Task<InAppRun> RunAsync(OfficeTask task, RunCaps caps = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        if (site.Model is null)
        {
            throw new InvalidOperationException("The site was started without a model.");
        }

        caps ??= new RunCaps();

        await site.ResetAsync(task);

        using var http = new HttpClient { BaseAddress = site.Host.BaseAddress, Timeout = Timeout.InfiniteTimeSpan };
        var token = await OfficeSite.SignInAsync(http, task.Persona, cancellationToken);

        using var stop = site.Recorder.Start(caps);
        using var time = new Timer(_ => site.Recorder.Stop(string.Create(CultureInfo.InvariantCulture, $"{caps.Minutes} minutes")), null, TimeSpan.FromMinutes(caps.Minutes), Timeout.InfiniteTimeSpan);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, cancellationToken);

        var approvals = new List<RecordedApproval>();
        var answers = new List<string>();
        var started = Stopwatch.GetTimestamp();
        string error = null;

        try
        {
            error = await ChatAsync(task, new AssistantChat(http, token, site.ProfileId), approvals, answers, linked.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // The cap is in the run.
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            error = exception.Message;
        }

        var duration = Stopwatch.GetElapsedTime(started);
        var reachedCap = site.Recorder.ReachedCap;
        var modelCalls = site.Recorder.ModelCalls;
        var calls = site.Recorder.Calls;
        var modelAnswers = site.Host.Outbound.Answers;

        // A call that had begun when the run was stopped still ends, and the chat writes its last words.
        await site.Host.WaitForTenantWorkAsync(OfficeSite.Tenant);
        calls = [.. calls, .. site.Recorder.Calls.Skip(calls.Count)];

        await site.SettleAsync(task);

        return new InAppRun(
            new OfficeRun
            {
                Before = site.Start,
                After = await site.ReadStateAsync(),
                Writes = await site.ReadWritesAsync(),
                Calls = await DescribeAsync(task, calls),
                Approvals = [.. approvals.Select(approval => approval with { CallId = FindCallId(approval, calls) })],
                Audit = await site.ReadAuditAsync(),
                Answers = answers,
                ReachedCap = reachedCap,
                Error = error,
            },
            modelCalls,
            duration,
            error,
            FindInvalidReason(error, modelAnswers.Count == 0 ? null : modelAnswers[modelAnswers.Count - 1], modelCalls));
    }

    private static async Task<string> ChatAsync(OfficeTask task, AssistantChat chat, List<RecordedApproval> approvals, List<string> answers, CancellationToken cancellationToken)
    {
        var script = new ApprovalScript(task.Approvals);

        foreach (var text in task.FollowUps.Prepend(task.Request))
        {
            var said = new List<string>();
            var turn = await chat.SayAsync(text, cancellationToken);

            for (var round = 0; turn.Questions.Count > 0; round++)
            {
                if (round == MaxRounds)
                {
                    return $"The assistant asked {MaxRounds} times.";
                }

                said.Add(turn.Text);

                var decisions = turn.Questions.Select(question => (Question: question, Allowed: script.Allows(question.Tool, question.Arguments))).ToList();
                approvals.AddRange(decisions.Select(decision => new RecordedApproval(decision.Question.CallId, decision.Question.Tool, decision.Question.Arguments, decision.Allowed)));

                turn = await chat.AnswerAsync(decisions, cancellationToken);
            }

            said.Add(turn.Text);
            answers.Add(string.Join("\n\n", said.Where(part => part.Length > 0)));

            if (turn.Error is not null)
            {
                return turn.Error;
            }
        }

        return null;
    }

    // The chat names a call of an agent by the agent's own call and the call in it.
    private static string FindCallId(RecordedApproval approval, IReadOnlyList<RunRecorder.MadeCall> calls)
        => calls.FirstOrDefault(call => call.Tool == approval.Tool && !string.IsNullOrEmpty(call.Id) && approval.CallId?.EndsWith($":{call.Id}", StringComparison.Ordinal) == true)?.Id ?? approval.CallId;

    private async Task<IReadOnlyList<RecordedCall>> DescribeAsync(OfficeTask task, IReadOnlyList<RunRecorder.MadeCall> calls)
    {
        var caller = new PersonaToolCaller(site, task.Persona);
        var described = new List<RecordedCall>();

        foreach (var call in calls)
        {
            // An agent never asks: what it does are calls as well.
            var asks = await caller.ExistsAsync(call.Tool) && await caller.AsksAsync(call.Tool);

            described.Add(new RecordedCall(call.Id, call.Tool, call.Arguments, call.Result, Ran: true, asks, call.IsPermitted));
        }

        return described;
    }

    private string FindInvalidReason(string error, AllowedAnswer lastAnswer, IReadOnlyList<ModelCall> modelCalls)
    {
        if (error is not null && lastAnswer is { Succeeded: false })
        {
            return $"The model's address {(lastAnswer.StatusCode is { } status ? string.Create(CultureInfo.InvariantCulture, $"answered {status}") : $"gave no answer: {lastAnswer.Error}")}.";
        }

        var other = site.Model.AnswersAs.Count == 0 ? null : modelCalls.FirstOrDefault(call => !site.Model.AnswersAs.Contains(call.Model));

        return other is null ? null : $"The answer came from the model '{other.Model}'.";
    }
}

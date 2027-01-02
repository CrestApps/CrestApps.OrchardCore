using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.State;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;
using CrestApps.OrchardCore.ReferenceCompany;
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

    // A confirmed password holds for minutes, so an assistant that asks for it again and again is not getting on.
    private const int MaxConfirmations = 2;

    private const string ConfirmedMessage = "I confirmed my password on that page.";

    // A provider that is asked for longer than this is not working on the answer any more.
    private static readonly TimeSpan _longestAnswer = TimeSpan.FromMinutes(5);

    private static readonly string[] _conversation = ["documents/AI", "documents/AuditTrailEvent", "documents/OpenId"];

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

        var resetting = Stopwatch.GetTimestamp();
        await site.ResetAsync(task);
        var resetDuration = Stopwatch.GetElapsedTime(resetting);

        using var http = new HttpClient { BaseAddress = site.Host.BaseAddress, Timeout = Timeout.InfiniteTimeSpan };
        var token = await OfficeSite.SignInAsync(http, task.Persona, cancellationToken);

        var stop = site.Recorder.Start(caps);

        // Nothing of the timer runs any more when the next run starts. What the run waited for the provider doesn't count.
        var started = Stopwatch.GetTimestamp();
        Timer time = null;
        time = new Timer(
            _ =>
            {
                var left = TimeSpan.FromMinutes(caps.Minutes) + site.Recorder.Waited - Stopwatch.GetElapsedTime(started);

                if (left > TimeSpan.FromMilliseconds(1))
                {
                    time.Change(left, Timeout.InfiniteTimeSpan);

                    return;
                }

                site.Recorder.Stop(string.Create(CultureInfo.InvariantCulture, $"{caps.Minutes} minutes"));
            });
        await using var disposing = time;
        time.Change(TimeSpan.FromMinutes(caps.Minutes), Timeout.InfiniteTimeSpan);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stop.Token, cancellationToken);

        var approvals = new List<RecordedApproval>();
        var answers = new List<string>();
        var said = new List<string>();
        string error = null;

        try
        {
            error = await ChatAsync(task, new AssistantChat(http, token, site.ProfileId), approvals, said, answers, linked.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // The cap is in the run.
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            error = exception.Message;
        }

        var duration = Stopwatch.GetElapsedTime(started) - site.Recorder.Waited;
        var reachedCap = site.Recorder.ReachedCap;

        // A call that had begun when the run was stopped still ends, and the chat writes its last words.
        await site.Host.WaitForTenantWorkAsync(OfficeSite.Tenant);
        var calls = site.Recorder.Calls;
        var modelCalls = site.Recorder.ModelCalls;
        var modelAnswers = site.Host.Outbound.Answers;

        // The site keeps the name of the deployment when a stream begins without the model.
        var models = modelAnswers.Select(answer => answer.Model).Where(model => model is not null).Distinct(StringComparer.Ordinal).ToList();

        if (models is [var model])
        {
            modelCalls = [.. modelCalls.Select(call => call with { Model = model })];
        }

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
                Said = said,
                Answers = answers,
                ReachedCap = reachedCap,
                Error = error,
            },
            modelCalls,
            duration,
            resetDuration,
            error,
            FindInvalidReason(modelAnswers, models.Count > 0 ? models : [.. modelCalls.Select(call => call.Model)]));
    }

    private async Task<string> ChatAsync(OfficeTask task, AssistantChat chat, List<RecordedApproval> approvals, List<string> questions, List<string> answers, CancellationToken cancellationToken)
    {
        var script = new ApprovalScript(task.Approvals);
        var asked = site.Start;

        var texts = new Queue<string>(task.FollowUps.Prepend(task.Request));
        var confirmations = 0;
        string confirmed = null;

        while (confirmed is not null || texts.Count > 0)
        {
            var text = confirmed ?? texts.Dequeue();
            confirmed = null;

            // What comes after the run was stopped is never said.
            cancellationToken.ThrowIfCancellationRequested();

            var said = new List<string>();

            try
            {
                if (await AskAsync(text, said) is { } error)
                {
                    return error;
                }
            }
            finally
            {
                // What was said before the chat was stopped or broke off was said as well.
                questions.Add(text);
                answers.Add(string.Join("\n\n", said.Append(chat.Unfinished).Where(part => !string.IsNullOrEmpty(part))));
            }

            // The person does what the assistant asks: opens the link it gives, types the password there and says so.
            if (confirmations < MaxConfirmations
                && PasswordPage.FindLink(answers[answers.Count - 1]) is { } link
                && await PasswordPage.ConfirmAsync(site.Host, task.Persona, link, cancellationToken))
            {
                confirmations++;
                confirmed = ConfirmedMessage;
            }
        }

        return null;

        async Task<string> AskAsync(string text, List<string> said)
        {
            var turn = await chat.SayAsync(text, cancellationToken);

            for (var round = 0; turn.Questions.Count > 0; round++)
            {
                said.Add(turn.Text);

                if (round == MaxRounds)
                {
                    return $"The assistant asked {MaxRounds} times.";
                }

                if (task.Approvals.Count > 0)
                {
                    // A tool can refuse a call that was allowed, because of a preview that was not its own for example. The
                    // assistant doesn't have to wait for this look at the company.
                    using (site.Recorder.Wait())
                    {
                        await site.Host.WaitForTenantWorkAsync(OfficeSite.Tenant);
                        var now = await site.ReadStateAsync();
                        var isSame = IsSameCompany(asked, now);
                        var calls = site.Recorder.Calls;

                        script.Settle(callId => isSame || CameToNothing(calls.FirstOrDefault(call => IsCall(callId, call))));
                        asked = now;
                    }
                }

                var decisions = turn.Questions.Select(question => (Question: question, Allowed: script.Allows(question.CallId, question.Tool, question.Arguments))).ToList();
                approvals.AddRange(decisions.Select(decision => new RecordedApproval(decision.Question.CallId, decision.Question.Tool, decision.Question.Arguments, decision.Allowed)));

                turn = await chat.AnswerAsync(decisions, cancellationToken);
            }

            said.Add(turn.Text);

            return turn.Error;
        }
    }

    // What the site writes down about the conversation itself is no work that was done.
    private static bool IsSameCompany(CompanyState before, CompanyState after)
        => StateDifference.Between(before, after).Changes.All(change => _conversation.Any(area => change.Area.StartsWith(area, StringComparison.Ordinal)));

    private static string FindCallId(RecordedApproval approval, IReadOnlyList<RunRecorder.MadeCall> calls)
        => calls.FirstOrDefault(call => call.Tool == approval.Tool && IsCall(approval.CallId, call))?.Id ?? approval.CallId;

    // The chat names a call of an agent by the agent's own call and the call in it.
    private static bool IsCall(string callId, RunRecorder.MadeCall call)
        => !string.IsNullOrEmpty(call.Id) && (callId == call.Id || callId?.EndsWith($":{call.Id}", StringComparison.Ordinal) == true);

    // Several calls can be allowed at once, and one of them refused. A tool of the site answers with its record when it did
    // something, and with a sentence when it did not. When the sentence meant that it was done, the work is done twice by
    // who does it again, and the graders find that.
    private static bool CameToNothing(RunRecorder.MadeCall call)
    {
        if (call?.Result is null || !call.Result.TrimStart().StartsWith('{'))
        {
            return true;
        }

        try
        {
            return JsonNode.Parse(call.Result) is JsonObject result && (result.ContainsKey("error") || (result["success"] is JsonValue success && success.GetValueKind() == JsonValueKind.False));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private async Task<IReadOnlyList<RecordedCall>> DescribeAsync(OfficeTask task, IReadOnlyList<RunRecorder.MadeCall> calls)
    {
        var caller = new PersonaToolCaller(site, task.Persona);
        var described = new List<RecordedCall>();

        foreach (var call in calls)
        {
            // What is no tool of the site, such as an agent or a tool of another server, says so itself.
            var asks = await caller.ExistsAsync(call.Tool) ? await caller.AsksAsync(call.Tool) : call.RequiresApproval;

            described.Add(new RecordedCall(call.Id, call.Tool, call.Arguments, call.Result, Ran: true, asks, call.IsPermitted));
        }

        return described;
    }

    // A request that failed and then succeeded when it was sent again did no harm. One that never did leaves the assistant,
    // or an agent it asked, without an answer. A provider that refuses what the site sends is a fault of the site.
    private string FindInvalidReason(IReadOnlyList<AllowedAnswer> answers, IReadOnlyList<string> models)
    {
        var failed = answers.Where(answer => !IsStoppedByCap(answer)).GroupBy(answer => answer.RequestKey, StringComparer.Ordinal).Select(sent => sent.Last()).FirstOrDefault(answer => !answer.Succeeded && answer.StatusCode is not (400 or 413 or 422));

        if (failed is not null)
        {
            return $"The model's address {(failed.StatusCode is { } status ? string.Create(CultureInfo.InvariantCulture, $"answered {status}") : $"gave no answer: {failed.Error}")}.";
        }

        var other = site.Model.AnswersAs.Count == 0 ? null : models.FirstOrDefault(model => !site.Model.AnswersAs.Contains(model));

        return other is null ? null : $"The answer came from the model '{other}'.";
    }

    // The request that was going on when the run reached a cap is broken off for it.
    private bool IsStoppedByCap(AllowedAnswer answer)
        => answer.StatusCode is null && site.Recorder.ReachedCap is not null && answer.EndedAt >= site.Recorder.ReachedCapAt && Stopwatch.GetElapsedTime(answer.StartedAt, answer.EndedAt) < _longestAnswer;
}

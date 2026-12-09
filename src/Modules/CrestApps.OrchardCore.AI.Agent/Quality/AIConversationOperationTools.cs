using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Quality;

/// <summary>
/// Replaces or clears the note the AI keeps about a contact across conversations, as the contact's AI memory card and
/// the conversations API do (<see cref="AIContactMemoryService.SetAsync"/>), with the permission to manage AI profiles.
/// </summary>
public sealed class SetAIContactMemoryTool : AICopilotTool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setAIContactMemory";

    /// <summary>
    /// Initializes a new instance of the <see cref="SetAIContactMemoryTool"/> class.
    /// </summary>
    public SetAIContactMemoryTool()
        : base($$"""
            "contactId": { "type": "string", "description": "The contact's content item id." },
            "text": { "type": "string", "description": "The whole new note, at most {{AIContactMemory.MaxLength}} characters. An empty text clears what the AI remembers about the contact." }
            """)
    {
    }

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Replaces the note the AI keeps about a contact across conversations, or clears it with an empty text. Read it first with getAIContactMemory.";

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, AIPermissions.ManageAIProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("contactId", out var contactId) || string.IsNullOrWhiteSpace(contactId))
        {
            return "Nothing was changed: give the contactId.";
        }

        if (!arguments.TryGetFirstString("text", true, out var text))
        {
            return "Nothing was changed: give the text of the new note, or an empty text to clear it.";
        }

        text = text?.Trim();

        if (text?.Length > AIContactMemory.MaxLength)
        {
            return $"Nothing was changed: keep the note to {AIContactMemory.MaxLength} characters; it has {text.Length}.";
        }

        var memoryService = services.GetRequiredService<AIContactMemoryService>();
        await memoryService.SetAsync(contactId.Trim(), text, cancellationToken: cancellationToken);

        var saved = await memoryService.GetAsync(contactId.Trim(), cancellationToken);

        return AgentToolResults.Json(new
        {
            contactId = contactId.Trim(),
            cleared = string.IsNullOrEmpty(text),
            memory = saved,
            note = string.IsNullOrEmpty(text)
                ? "The AI no longer remembers anything about this contact; its next conversations start a new note."
                : "The AI uses this note in the contact's next conversations, and rewrites it as they go.",
        });
    }
}

/// <summary>
/// Runs the profile's post-session analysis on a stored conversation again (post-session tasks and conversion goals),
/// as the conversations API and the "Rerun AI Conversation Analysis" workflow task do, through
/// <see cref="AIConversationReanalysisService"/>.
/// </summary>
public sealed class ReanalyzeAIConversationTool : AICopilotTool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "reanalyzeAIConversation";

    /// <summary>
    /// Initializes a new instance of the <see cref="ReanalyzeAIConversationTool"/> class.
    /// </summary>
    public ReanalyzeAIConversationTool()
        : base("""
            "sessionId": { "type": "string", "description": "The session ID of the conversation, from listAIConversations." }
            """)
    {
    }

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Runs the profile's post-session analysis (tasks and conversion goals) on a conversation again and returns the new results. It makes paid model calls.";

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, AIPermissions.ManageAIProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("sessionId", out var sessionId) || string.IsNullOrWhiteSpace(sessionId))
        {
            return "Nothing was analyzed: give the sessionId. Use listAIConversations to find it.";
        }

        var service = services.GetService<AIConversationReanalysisService>();

        if (service is null)
        {
            return "Nothing was analyzed: AI conversations are not available on this site.";
        }

        var result = await service.ReanalyzeAsync(sessionId.Trim(), cancellationToken);

        return result.Status switch
        {
            AIConversationReanalysisStatus.NotFound => $"Nothing was analyzed: no AI conversation with the session ID '{sessionId.Trim()}' and an existing profile was found. Use listAIConversations to find it.",
            AIConversationReanalysisStatus.NothingToAnalyze => $"Nothing was analyzed: the profile '{AIConfigurationGuard.GetTitle(result.Profile)}' has no post-session analysis to run. Its post-session tasks and conversion goals are set with updateAIProfileSettings.",
            _ => AgentToolResults.Json(new
            {
                analyzed = true,
                sessionId = result.Session.SessionId,
                profile = AIConfigurationGuard.GetTitle(result.Profile),
                results = result.Session.PostSessionResults.ToDictionary(entry => entry.Key, entry => entry.Value?.Value),
                note = "Any task that failed is retried with the next run of the session close task.",
            }),
        };
    }
}

/// <summary>
/// Scores a stored conversation against criteria with the utility model and saves the evaluation, as the conversations
/// API does (<see cref="AIConversationEvaluationService.EvaluateSessionAsync"/>).
/// </summary>
public sealed class EvaluateAIConversationTool : AICopilotTool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "evaluateAIConversation";

    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluateAIConversationTool"/> class.
    /// </summary>
    public EvaluateAIConversationTool()
        : base("""
            "sessionId": { "type": "string", "description": "The session ID of the conversation, from listAIConversations." },
            "criteria": { "type": "array", "items": { "type": "string" }, "description": "What the conversation should do, one criterion per entry, such as 'Confirms the order number before refunding'." },
            "passingScore": { "type": "integer", "description": "The lowest score, 0 to 100, that passes. Defaults to 70." },
            "label": { "type": "string", "description": "An optional label that groups evaluations, such as 'refund review'." }
            """)
    {
    }

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Scores a conversation against criteria with the utility model and saves the evaluation (score, pass or fail, criteria met, issues). It makes a paid model call.";

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, AIPermissions.ManageAIProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("sessionId", out var sessionId) || string.IsNullOrWhiteSpace(sessionId))
        {
            return "Nothing was evaluated: give the sessionId. Use listAIConversations to find it.";
        }

        if (!AgentToolArguments.TryReadStrings(arguments, "criteria", out var criteria) || criteria is null || !criteria.Any(criterion => !string.IsNullOrWhiteSpace(criterion)))
        {
            return "Nothing was evaluated: give the criteria, one per entry.";
        }

        var passingScore = ReadScore(arguments);

        if (passingScore is null)
        {
            return "Nothing was evaluated: passingScore must be from 0 to 100.";
        }

        arguments.TryGetFirstString("label", out var label);

        if (await services.GetRequiredService<CrestApps.Core.AI.Chat.IAIChatSessionManager>().FindByIdAsync(sessionId.Trim(), cancellationToken) is null)
        {
            return $"Nothing was evaluated: no AI conversation has the session ID '{sessionId.Trim()}'. Use listAIConversations to find it.";
        }

        var evaluation = await services.GetRequiredService<AIConversationEvaluationService>().EvaluateSessionAsync(
            sessionId.Trim(),
            [.. criteria.Where(criterion => !string.IsNullOrWhiteSpace(criterion)).Select(criterion => criterion.Trim())],
            passingScore.Value,
            label?.Trim(),
            cancellationToken);

        if (evaluation is null)
        {
            return "Nothing was evaluated: the conversation has nothing the customer said, or no utility model is available to judge it.";
        }

        return AgentToolResults.Json(await DescribeAsync(services, evaluation));
    }

    internal static int? ReadScore(AIFunctionArguments arguments)
    {
        if (!arguments.TryGetFirstString("passingScore", out var text) || string.IsNullOrWhiteSpace(text))
        {
            return AIConversationEvaluator.DefaultPassingScore;
        }

        return int.TryParse(text, out var score) && score is >= 0 and <= 100 ? score : null;
    }

    internal static async Task<object> DescribeAsync(IServiceProvider services, AIConversationEvaluation evaluation)
        => new
        {
            evaluationId = evaluation.ItemId,
            sessionId = evaluation.SessionId,
            score = evaluation.Score,
            passingScore = evaluation.PassingScore,
            passed = evaluation.Passed,
            resolved = evaluation.Resolved,
            sentiment = evaluation.Sentiment,
            summary = evaluation.Summary,
            criteria = evaluation.Criteria.Select(criterion => new { name = criterion.Name, met = criterion.Met, reason = criterion.Reason }).ToList(),
            issues = evaluation.Issues.Select(issue => new { kind = issue.Kind, detail = issue.Detail, quote = issue.Quote }).ToList(),
            evaluated = await AgentToolResults.ToLocalAsync(services.GetRequiredService<ILocalClock>(), evaluation.EvaluatedUtc),
        };
}

/// <summary>
/// Runs a test conversation where a model plays the customer from a scenario and the profile answers with its tools on,
/// then has it judged, as the conversations API's simulation does (<see cref="AIConversationSimulator"/>). Because the
/// profile's tools really run, a simulation can send e-mails or change records, so it asks for approval; the running
/// assistant is never simulated.
/// </summary>
public sealed class SimulateAIConversationTool : AICopilotTool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "simulateAIConversation";

    /// <summary>
    /// Initializes a new instance of the <see cref="SimulateAIConversationTool"/> class.
    /// </summary>
    public SimulateAIConversationTool()
        : base("""
            "profileId": { "type": "string", "description": "The ID of the profile to test, from listAIProfiles." },
            "scenario": { "type": "string", "description": "Who the simulated customer is and what they want, such as 'A customer whose order 1042 arrived broken wants a refund'." },
            "maxTurns": { "type": "integer", "description": "The most customer turns, 1 to 20. Defaults to 8." },
            "criteria": { "type": "array", "items": { "type": "string" }, "description": "What the profile should do, one per entry. With criteria the conversation is judged and the evaluation saved." },
            "passingScore": { "type": "integer", "description": "The lowest score, 0 to 100, that passes. Defaults to 70." },
            "label": { "type": "string", "description": "An optional label that groups the evaluation." }
            """)
    {
    }

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Runs a test conversation where a model plays the customer from a scenario and the profile answers with its tools on, then judges it against criteria. The profile's tools really run, so it can send e-mails or change records. It makes paid model calls; testAIProfile turns tools off instead.";

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, AIPermissions.ManageAIProfiles))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("profileId", out var profileId);
        arguments.TryGetFirstString("scenario", out var scenario);

        if (string.IsNullOrWhiteSpace(scenario))
        {
            return "Nothing was simulated: describe who the customer is and what they want in scenario.";
        }

        var maxTurns = AIConversationSimulator.DefaultMaxTurns;

        if (arguments.TryGetFirstString("maxTurns", out var turnsText) && !string.IsNullOrWhiteSpace(turnsText) &&
            (!int.TryParse(turnsText, out maxTurns) || maxTurns is < 1 or > 20))
        {
            return "Nothing was simulated: maxTurns must be from 1 to 20.";
        }

        var passingScore = EvaluateAIConversationTool.ReadScore(arguments);

        if (passingScore is null)
        {
            return "Nothing was simulated: passingScore must be from 0 to 100.";
        }

        if (!AgentToolArguments.TryReadStrings(arguments, "criteria", out var criteria))
        {
            return "Nothing was simulated: criteria must be a list, one criterion per entry.";
        }

        var profile = string.IsNullOrWhiteSpace(profileId)
            ? null
            : await services.GetRequiredService<IAIProfileManager>().FindByIdAsync(profileId.Trim(), cancellationToken);

        if (profile is null)
        {
            return $"Nothing was simulated: no AI profile has the ID '{profileId}'. Use listAIProfiles to find it.";
        }

        // The assistant running this chat would answer itself, with its own tools, from inside its own turn.
        if ((await AIConfigurationGuard.GetProtectedAsync(services, cancellationToken)).IsProtected(profile))
        {
            return AIProfileToolSupport.RunningAssistantRefusal($"the profile '{AIConfigurationGuard.GetTitle(profile)}'", AIProfileToolSupport.GetProfileEditPath(services, profile.ItemId));
        }

        var simulation = await services.GetRequiredService<AIConversationSimulator>().SimulateAsync(new AIConversationSimulationRequest
        {
            Profile = profile,
            Scenario = scenario.Trim(),
            MaxTurns = maxTurns,
        }, cancellationToken);

        var cleaned = (criteria ?? []).Where(criterion => !string.IsNullOrWhiteSpace(criterion)).Select(criterion => criterion.Trim()).ToList();
        AIConversationEvaluation evaluation = null;

        if (cleaned.Count > 0)
        {
            arguments.TryGetFirstString("label", out var label);
            evaluation = await services.GetRequiredService<AIConversationEvaluationService>().EvaluateTurnsAsync(
                profile,
                null,
                simulation.Turns,
                cleaned,
                passingScore.Value,
                label?.Trim(),
                simulation.Instructions,
                null,
                cancellationToken: cancellationToken);
        }

        return AgentToolResults.Json(new
        {
            profile = AIConfigurationGuard.GetTitle(profile),
            customerEnded = simulation.CustomerEnded,
            turns = simulation.Turns.Select(turn => new { role = turn.Role, text = turn.Text }).ToList(),
            evaluation = evaluation is null ? null : await EvaluateAIConversationTool.DescribeAsync(services, evaluation),
            note = cleaned.Count == 0
                ? "The conversation was not judged; give criteria to have it scored."
                : evaluation is null ? "The conversation could not be judged: no utility model is available." : null,
        });
    }
}

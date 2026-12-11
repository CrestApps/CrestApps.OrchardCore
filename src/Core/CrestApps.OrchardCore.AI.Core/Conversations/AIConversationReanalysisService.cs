using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Chat.Services;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;

namespace CrestApps.OrchardCore.AI.Core.Conversations;

/// <summary>
/// Runs a profile's post-session analysis on a stored conversation again: it clears the conversation's earlier results
/// and runs the profile's post-session tasks and conversion goals now. The conversations API, the "Rerun AI Conversation
/// Analysis" workflow task and the <c>reanalyzeAIConversation</c> AI tool share it.
/// </summary>
public sealed class AIConversationReanalysisService
{
    private readonly IAIChatSessionManager _sessionManager;
    private readonly IAIChatSessionPromptStore _promptStore;
    private readonly IAIProfileManager _profileManager;
    private readonly AIChatSessionPostCloseProcessor _postCloseProcessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIConversationReanalysisService"/> class.
    /// </summary>
    /// <param name="sessionManager">The AI session manager.</param>
    /// <param name="promptStore">The store of the sessions' messages.</param>
    /// <param name="profileManager">The AI profile manager.</param>
    /// <param name="postCloseProcessor">The processor that runs the post-session tasks.</param>
    public AIConversationReanalysisService(
        IAIChatSessionManager sessionManager,
        IAIChatSessionPromptStore promptStore,
        IAIProfileManager profileManager,
        AIChatSessionPostCloseProcessor postCloseProcessor)
    {
        _sessionManager = sessionManager;
        _promptStore = promptStore;
        _profileManager = profileManager;
        _postCloseProcessor = postCloseProcessor;
    }

    /// <summary>
    /// Runs the post-session analysis of a conversation again. Whatever was redone is saved; what failed is retried by
    /// the session close task like any other.
    /// </summary>
    /// <param name="sessionId">The AI session.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The outcome and the session, whose <see cref="AIChatSession.PostSessionResults"/> hold the new results.</returns>
    public async Task<AIConversationReanalysisResult> ReanalyzeAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var session = string.IsNullOrWhiteSpace(sessionId) ? null : await _sessionManager.FindByIdAsync(sessionId.Trim(), cancellationToken);
        var profile = string.IsNullOrEmpty(session?.ProfileId) ? null : await _profileManager.FindByIdAsync(session.ProfileId, cancellationToken);

        if (session is null || profile is null)
        {
            return new AIConversationReanalysisResult(AIConversationReanalysisStatus.NotFound, session, profile);
        }

        Reset(session);

        if (!_postCloseProcessor.QueueIfNeeded(profile, session))
        {
            return new AIConversationReanalysisResult(AIConversationReanalysisStatus.NothingToAnalyze, session, profile);
        }

        try
        {
            await _postCloseProcessor.ProcessAsync(profile, session, await _promptStore.GetPromptsAsync(session.SessionId), cancellationToken);
        }
        finally
        {
            await _sessionManager.SaveAsync(session, cancellationToken);
        }

        return new AIConversationReanalysisResult(AIConversationReanalysisStatus.Done, session, profile);
    }

    /// <summary>
    /// Clears what an earlier post-session analysis left on a conversation, so it runs again.
    /// </summary>
    /// <param name="session">The AI session.</param>
    public static void Reset(AIChatSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        session.PostSessionResults.Clear();
        session.IsPostSessionTasksProcessed = false;
        session.IsConversionGoalsEvaluated = false;
        session.PostSessionProcessingAttempts = 0;
        session.PostSessionProcessingLastAttemptUtc = null;
    }
}

/// <summary>
/// What running a conversation's analysis again did.
/// </summary>
public enum AIConversationReanalysisStatus
{
    /// <summary>
    /// The analysis ran.
    /// </summary>
    Done,

    /// <summary>
    /// The profile has no post-session analysis to run.
    /// </summary>
    NothingToAnalyze,

    /// <summary>
    /// There is no such conversation, or its profile no longer exists.
    /// </summary>
    NotFound,
}

/// <summary>
/// The outcome of running a conversation's analysis again.
/// </summary>
/// <param name="Status">What happened.</param>
/// <param name="Session">The AI session, or <see langword="null"/> when it was not found.</param>
/// <param name="Profile">The session's AI profile, or <see langword="null"/> when it was not found.</param>
public sealed record AIConversationReanalysisResult(AIConversationReanalysisStatus Status, AIChatSession Session, AIProfile Profile);

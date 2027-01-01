using System.Threading.Channels;
using CrestApps.Core.AI.Chat.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Security;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Models;

namespace CrestApps.OrchardCore.AI.Chat.Hubs;

/// <summary>
/// Says whose usage the requests of the hub are that carry no chat session. Every other request names its profile through
/// the session of its turn.
/// </summary>
public partial class AIChatHub
{
    /// <summary>
    /// Checks a message before the turn, counting what the guardrail's model uses as the profile's. The check runs
    /// before the turn has a session, which is what names the profile later on.
    /// </summary>
    protected override async Task<PromptSecurityResult> ValidatePromptSecurityAsync(
        IServiceProvider services,
        AIProfile profile,
        string sessionId,
        string prompt,
        CancellationToken cancellationToken)
    {
        using var agentScope = AIAgentUsageScope.Begin(profile);

        return await base.ValidatePromptSecurityAsync(services, profile, sessionId, prompt, cancellationToken);
    }

    /// <summary>
    /// Writes the title of a session, counting what the model uses as the profile's. The title is written before the
    /// session is the one the turn runs for.
    /// </summary>
    protected override async Task<string> GenerateSessionTitleAsync(IServiceProvider services, AIProfile profile, string userPrompt)
    {
        using var agentScope = AIAgentUsageScope.Begin(profile);

        return await base.GenerateSessionTitleAsync(services, profile, userPrompt);
    }

    /// <summary>
    /// Runs a utility profile, which has no session, counting what the model uses as the profile's.
    /// </summary>
    protected override async Task ProcessUtilityAsync(
        ChannelWriter<CompletionPartialMessage> writer,
        IServiceProvider services,
        AIProfile profile,
        string prompt,
        CancellationToken cancellationToken)
    {
        using var agentScope = AIAgentUsageScope.Begin(profile);

        await base.ProcessUtilityAsync(writer, services, profile, prompt, cancellationToken);
    }

    /// <summary>
    /// Holds a spoken conversation, counting the speech-to-text and text-to-speech it uses as the profile's.
    /// </summary>
    public override async Task StartConversation(string profileId, string sessionId, IAsyncEnumerable<string> audioChunks, string audioFormat = null, string language = null)
    {
        using var agentScope = AIAgentUsageScope.Begin(new AIAgentUsage { ProfileId = profileId });

        await base.StartConversation(profileId, sessionId, audioChunks, audioFormat, language);
    }

    /// <summary>
    /// Transcribes dictated audio, counting the speech-to-text it uses as the profile's.
    /// </summary>
    public override async Task SendAudioStream(string profileId, string sessionId, IAsyncEnumerable<string> audioChunks, string audioFormat = null, string language = null)
    {
        using var agentScope = AIAgentUsageScope.Begin(new AIAgentUsage { ProfileId = profileId });

        await base.SendAudioStream(profileId, sessionId, audioChunks, audioFormat, language);
    }
}

using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// The AI usage report counts a request as the AI profile of its chat session, or as the one <c>AIAgentUsageScope</c> says
/// is running. A feature that runs a profile with neither puts the profile's cost on the "No AI agent" row, and nothing
/// fails: the feature works, and the report is wrong. So every file that asks a model on behalf of a profile begins the
/// scope, or gives the request its session.
/// </summary>
/// <remarks>
/// A deferred task runs after the code that added it, outside its scope, so it is judged by itself. The scan reads the
/// source, not the calls: a file with two runs in one block passes with one scope. The tests of the chat hub, the
/// completion API, the Agent-to-Agent host and the session closer read the agent where the model is asked instead.
/// </remarks>
public sealed partial class AIAgentUsageScopeArchitectureTests
{
    // The parts of a class that run in the scope another part begins.
    private static readonly Dictionary<string, string> _begunIn = new(StringComparer.Ordinal)
    {
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.Handoff.cs"] = "src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.cs",
        ["src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.ShouldRespond.cs"] = "src/Core/CrestApps.OrchardCore.Omnichannel.Automation.Core/AutomatedConversationHandler.cs",
    };

    [Fact]
    public void AFileThatRunsAnAIProfile_SaysWhoseUsageItIs()
    {
        // Act
        var files = Ratchet.EnumerateFiles("src").ToDictionary(file => file.RelativePath, Ratchet.ReadAllText, StringComparer.Ordinal);
        var running = files.Where(file => RunsAProfile(file.Value)).ToList();
        var silent = running
            .Where(file => RunsAProfileSilently(file.Value))
            .Select(file => file.Key)
            .ToList();
        var unexplained = silent
            .Where(path => !_begunIn.TryGetValue(path, out var begunIn) || !BeginsTheScope(files[begunIn]))
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert
        Assert.True(running.Count >= 20, $"Only {running.Count} files that run an AI profile were found; the scan no longer matches the source.");
        Assert.True(
            unexplained.Count == 0,
            $"These files ask a model on behalf of an AI profile without saying so. Begin AIAgentUsageScope.Begin(profile) around the request, beside its AIUsageScope, or set the chat session on it:{Environment.NewLine}{string.Join(Environment.NewLine, unexplained)}");
        Assert.Empty(_begunIn.Keys.Except(silent, StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("var context = await _builder.BuildAsync(profile); await _completionService.CompleteAsync(deployment, messages, context);", true)]
    [InlineData("var context = await _builder.BuildAsync(turn.Profile, b => { }); var client = await _factory.CreateChatClientAsync(deployment);", true)]
    [InlineData("using var agentScope = AIAgentUsageScope.Begin(profile); await _guardrails.CheckAsync(profile, text);", false)]
    [InlineData("await _guardrails.CheckAsync(profile, text); context.AdditionalProperties[\"Session\"] = session;", true)]
    [InlineData("var context = await _builder.BuildAsync(profile); context.AdditionalProperties[\"Session\"] = session; await _completionService.CompleteAsync(deployment, messages, context);", false)]
    [InlineData("using var agentScope = AIAgentUsageScope.Begin(profile); ShellScope.AddDeferredTask(async scope => { var context = await builder.BuildAsync(profile); await service.CompleteAsync(deployment, messages, context); });", true)]
    [InlineData("DeferredWork.Add(\"conclusion\", async scope => { using var agentScope = AIAgentUsageScope.Begin(profile); var context = await builder.BuildAsync(profile); await service.CompleteAsync(deployment, messages, context); });", false)]
    [InlineData("var context = await _builder.BuildAsync(interaction); await _completionService.CompleteAsync(deployment, messages, context);", false)]
    [InlineData("// await _builder.BuildAsync(profile); await _completionService.CompleteAsync(deployment, messages, context);", false)]
    public void TheScan_FindsARunOfAProfile_ThatSaysNothing(string source, bool silent)
        => Assert.Equal(silent, RunsAProfileSilently(source));

    private static bool RunsAProfileSilently(string source)
        => DeferredTask().Split(CSharpSourceMask.Comments(source)).Any(block =>
            !BeginsTheScope(block) &&
            (ChecksForAProfile().IsMatch(block) || (AsksForAProfile(block) && !NamesTheSession(block))));

    // Masking is slow, so only a file that seems to run a profile is read again without its comments.
    private static bool RunsAProfile(string source)
        => Runs(source) && Runs(CSharpSourceMask.CommentsAndLiterals(source));

    private static bool Runs(string code)
        => AsksForAProfile(code) || ChecksForAProfile().IsMatch(code);

    private static bool AsksForAProfile(string code)
        => BuildsAProfilesContext().IsMatch(code) && AsksAModel().IsMatch(code);

    private static bool BeginsTheScope(string code)
        => code.Contains("AIAgentUsageScope.Begin(", StringComparison.Ordinal) ||
            code.Contains("PostSessionCaller.RunAsNoOneAsync(", StringComparison.Ordinal);

    private static bool NamesTheSession(string code)
        => code.Contains("AdditionalProperties[\"Session\"] =", StringComparison.Ordinal) ||
            code.Contains("[AICompletionContextKeys.Session] =", StringComparison.Ordinal);

    [GeneratedRegex(@"\b(?:AddDeferredTask|DeferredWork\.Add)\(")]
    private static partial Regex DeferredTask();

    [GeneratedRegex(@"\.BuildAsync\(\s*(?:\w+\.)*[pP]rofile\s*[,)]")]
    private static partial Regex BuildsAProfilesContext();

    [GeneratedRegex(@"\.(?:CreateChatClientAsync|CompleteAsync|CompleteStreamingAsync)\(")]
    private static partial Regex AsksAModel();

    // The guardrails' check and the analysis of a finished session ask a model for the profile they are given, and take no
    // session that says so.
    [GeneratedRegex(@"(?:[gG]uardrails?|\bAIGuardrailService>\(\)|[pP]ostCloseProcessor)\s*\.(?:CheckAsync|ProcessAsync)\(\s*(?:\w+\.)*[pP]rofile\b")]
    private static partial Regex ChecksForAProfile();
}

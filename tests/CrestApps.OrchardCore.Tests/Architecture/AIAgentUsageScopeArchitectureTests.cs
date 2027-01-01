using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// The AI usage report counts a request as the AI profile of its chat session, or as the one <c>AIAgentUsageScope</c> says
/// is running. A feature that runs a profile with neither puts the profile's cost on the "No AI agent" row, and nothing
/// fails: the feature works, and the report is wrong. So every class that asks a model on behalf of a profile begins the
/// scope, or gives the request its session.
/// </summary>
public sealed partial class AIAgentUsageScopeArchitectureTests
{
    [Fact]
    public void AClassThatRunsAnAIProfile_SaysWhoseUsageItIs()
    {
        // Act
        var running = Ratchet.EnumerateFiles("src")
            .GroupBy(file => ClassKey(file.RelativePath), StringComparer.Ordinal)
            .Select(files => (Class: files.Key, Source: string.Join('\n', files.Select(Ratchet.ReadAllText))))
            .Where(candidate => RunsAProfile(candidate.Source))
            .ToList();
        var silent = running
            .Where(candidate => !SaysWhoseUsageItIs(candidate.Source))
            .Select(candidate => candidate.Class)
            .Order(StringComparer.Ordinal)
            .ToList();

        // Assert
        Assert.True(running.Count >= 15, $"Only {running.Count} classes that run an AI profile were found; the scan no longer matches the source.");
        Assert.True(
            silent.Count == 0,
            $"These classes ask a model on behalf of an AI profile without saying so. Begin AIAgentUsageScope.Begin(profile) around the request, beside its AIUsageScope, or set the chat session on it:{Environment.NewLine}{string.Join(Environment.NewLine, silent)}");
    }

    [Theory]
    [InlineData("var context = await _builder.BuildAsync(profile); await _completionService.CompleteAsync(deployment, messages, context);", true, false)]
    [InlineData("var context = await _builder.BuildAsync(turn.Profile, b => { }); var client = await _factory.CreateChatClientAsync(deployment);", true, false)]
    [InlineData("using var agentScope = AIAgentUsageScope.Begin(profile); await _guardrails.CheckAsync(profile, text);", true, true)]
    [InlineData("var context = await _builder.BuildAsync(profile); context.AdditionalProperties[\"Session\"] = session; await _completionService.CompleteAsync(deployment, messages, context);", true, true)]
    [InlineData("var context = await _builder.BuildAsync(interaction); await _completionService.CompleteAsync(deployment, messages, context);", false, false)]
    [InlineData("// await _builder.BuildAsync(profile); await _completionService.CompleteAsync(deployment, messages, context);", false, false)]
    public void TheScan_FindsAClassThatRunsAProfile_AndWhetherItSaysSo(string source, bool runs, bool says)
    {
        Assert.Equal(runs, RunsAProfile(source));
        Assert.Equal(says, SaysWhoseUsageItIs(source));
    }

    // A partial class is one class: "AutomatedConversationHandler.Handoff.cs" runs in the scope its main file begins.
    private static string ClassKey(string path)
    {
        var folder = path.LastIndexOf('/') + 1;
        var extension = path.IndexOf('.', folder);

        return path[..extension];
    }

    private static bool RunsAProfile(string source)
    {
        var code = CSharpSourceMask.CommentsAndLiterals(source);

        return (BuildsAProfilesContext().IsMatch(code) && AsksAModel().IsMatch(code)) || RunsAProfilesCheck().IsMatch(code);
    }

    private static bool SaysWhoseUsageItIs(string source)
        => source.Contains("AIAgentUsageScope.Begin(", StringComparison.Ordinal) ||
            source.Contains("PostSessionCaller.RunAsNoOneAsync(", StringComparison.Ordinal) ||
            source.Contains("AdditionalProperties[\"Session\"] =", StringComparison.Ordinal) ||
            source.Contains("[AICompletionContextKeys.Session] =", StringComparison.Ordinal);

    [GeneratedRegex(@"\.BuildAsync\(\s*(?:\w+\.)*[pP]rofile\s*[,)]")]
    private static partial Regex BuildsAProfilesContext();

    [GeneratedRegex(@"\.(?:CreateChatClientAsync|CompleteAsync|CompleteStreamingAsync)\(")]
    private static partial Regex AsksAModel();

    // The guardrails' check and the analysis of a finished session ask a model for the profile they are given.
    [GeneratedRegex(@"(?:[gG]uardrails?|\bAIGuardrailService>\(\)|[pP]ostCloseProcessor)\s*\.(?:CheckAsync|ProcessAsync)\(\s*(?:\w+\.)*[pP]rofile\b")]
    private static partial Regex RunsAProfilesCheck();
}

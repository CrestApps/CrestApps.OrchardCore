using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Tests.AI.Agents;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The approval card of a tool that asks shows a sentence that says what the call would do
/// (<see cref="CrestApps.OrchardCore.AI.Calls.IAIToolCallDescriber"/>).
/// </summary>
public sealed partial class AIToolCallDescriptionListTests
{
    [Fact]
    public void AToolThatAsks_SaysWhatItWouldDo()
    {
        // Act
        var silent = AIAgentRosterTests.RegisteredTools.Tools.Values
            .Where(tool => tool.RequiresApproval && tool.ApprovalSummaryWriter is null)
            .Select(tool => tool.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Assert
        var missing = silent.Except(_withoutASentence, StringComparer.Ordinal).ToArray();
        var written = _withoutASentence.Except(silent, StringComparer.Ordinal).ToArray();

        Assert.True(missing.Length == 0, "Write the sentence of these tools: " + string.Join(", ", missing));
        Assert.True(written.Length == 0, "These have a sentence now, so take them off the list: " + string.Join(", ", written));
    }
}

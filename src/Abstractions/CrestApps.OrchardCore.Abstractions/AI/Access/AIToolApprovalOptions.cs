namespace CrestApps.OrchardCore.AI.Access;

/// <summary>
/// Which tools ask, or don't ask, the person in a chat before a call, where the tool's kind alone gives the wrong answer.
/// The tool registry applies it to the tools it offers.
/// </summary>
public sealed class AIToolApprovalOptions
{
    private readonly HashSet<string> _askFirst = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Func<IServiceProvider, ValueTask<bool>>> _runWithoutAsking = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the names of the tools that ask a person before each call although their kind does not.
    /// </summary>
    public IReadOnlyCollection<string> AskFirstTools => _askFirst;

    /// <summary>
    /// Makes a tool ask the person in the chat before each call. Use it for a tool that writes and whose call visitors see
    /// at once, such as one that publishes content: text the model reads can tell it to call the tool. Work without a
    /// person, such as a workflow or an API key, has nobody to ask and runs the tool as its role allows.
    /// </summary>
    /// <param name="toolName">The name of the tool.</param>
    /// <returns>The options.</returns>
    public AIToolApprovalOptions AskFirst(string toolName)
    {
        ArgumentException.ThrowIfNullOrEmpty(toolName);

        _askFirst.Add(toolName);

        return this;
    }

    /// <summary>
    /// Lets a tool run without asking while a condition holds, although its kind asks. The condition is checked each time
    /// the tools of a turn are read. A tool registered with <c>RequireApproval()</c> asks whatever the condition says.
    /// </summary>
    /// <param name="toolName">The name of the tool.</param>
    /// <param name="condition">Whether the tool can do no harm for the current caller and conversation.</param>
    /// <returns>The options.</returns>
    public AIToolApprovalOptions RunWithoutAskingWhen(string toolName, Func<IServiceProvider, ValueTask<bool>> condition)
    {
        ArgumentException.ThrowIfNullOrEmpty(toolName);
        ArgumentNullException.ThrowIfNull(condition);

        _runWithoutAsking[toolName] = condition;

        return this;
    }

    /// <summary>
    /// Determines whether a tool asks a person before each call although its kind does not.
    /// </summary>
    /// <param name="toolName">The name of the tool.</param>
    /// <returns><see langword="true"/> when it asks.</returns>
    public bool AsksFirst(string toolName)
        => !string.IsNullOrEmpty(toolName) && _askFirst.Contains(toolName);

    /// <summary>
    /// Determines whether a tool whose kind asks may run without asking now.
    /// </summary>
    /// <param name="toolName">The name of the tool.</param>
    /// <param name="services">The services of the turn.</param>
    /// <returns><see langword="true"/> when the tool has a condition and it holds.</returns>
    public ValueTask<bool> RunsWithoutAskingAsync(string toolName, IServiceProvider services)
        => !string.IsNullOrEmpty(toolName) && _runWithoutAsking.TryGetValue(toolName, out var condition)
            ? condition(services)
            : ValueTask.FromResult(false);
}

using System.Text.Json;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Core.Conversations;

/// <summary>
/// A tool that reports what it was asked and what it returned each time it has run.
/// </summary>
public sealed class RecordedAIFunction : DelegatingAIFunction
{
    private static readonly JsonSerializerOptions _jsonOptions = new(AIJsonUtilities.DefaultOptions) { WriteIndented = false };

    private readonly Action<AIToolRun> _ran;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordedAIFunction"/> class.
    /// </summary>
    /// <param name="innerFunction">The tool to run.</param>
    /// <param name="ran">Called when the tool has run. It is not called when the tool throws.</param>
    public RecordedAIFunction(AIFunction innerFunction, Action<AIToolRun> ran)
        : base(innerFunction)
    {
        ArgumentNullException.ThrowIfNull(ran);

        _ran = ran;
    }

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var result = await base.InvokeCoreAsync(arguments, cancellationToken);

        _ran(new AIToolRun
        {
            Name = Name,
            Arguments = DescribeArguments(arguments),
            Result = ToText(result),
        });

        return result;
    }

    /// <summary>
    /// Gets the text a run keeps of the arguments a tool was called with, so a later call can be compared with it.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <returns>The arguments as JSON.</returns>
    internal static string DescribeArguments(AIFunctionArguments arguments)
        => ToText(new Dictionary<string, object>(arguments));

    private static string ToText(object value)
    {
        switch (value)
        {
            case null:
                return string.Empty;
            case string text:
                return text;
            case JsonElement { ValueKind: JsonValueKind.String } element:
                return element.GetString();
        }

        try
        {
            return JsonSerializer.Serialize(value, _jsonOptions);
        }
        catch (Exception ex) when (ex is NotSupportedException or JsonException)
        {
            // The tool has run, so a value that has no JSON form must not turn the call into a failed one.
            return value.ToString();
        }
    }
}

using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Calls;

/// <summary>
/// Says in one plain sentence what a call of an AI tool would do, such as "Void invoice INV-1001 of Dana Reed: 120.00 USD
/// will no longer be owed". The person who is asked to approve the call reads it above the call's arguments.
/// </summary>
/// <remarks>
/// <para>
/// Register one with <see cref="AIToolCallDescriberServiceCollectionExtensions.AddAIToolCallDescriber{TDescriber}"/>. It
/// runs on the server, after the access rule of the tool let the call through, and changes nothing.
/// </para>
/// <para>
/// Names and amounts come from the records, never from what the model wrote. When an argument does not match the record, the
/// sentence says that the call will be refused, and why. When the tool itself checks whether the caller may see the record,
/// the describer checks it too and returns <see langword="null"/> when they may not.
/// </para>
/// </remarks>
public interface IAIToolCallDescriber
{
    /// <summary>
    /// Describes a call.
    /// </summary>
    /// <param name="toolName">The name of the tool, for a describer of several tools.</param>
    /// <param name="arguments">The arguments of the call, with the services of the request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sentence, as plain text, or <see langword="null"/> to show the arguments alone.</returns>
    ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken);
}

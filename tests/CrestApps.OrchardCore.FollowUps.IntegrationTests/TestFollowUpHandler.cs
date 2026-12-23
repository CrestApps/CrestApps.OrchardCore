using System.Collections.Concurrent;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;

namespace CrestApps.OrchardCore.FollowUps.IntegrationTests;

/// <summary>
/// The handler of the test kind: it counts what it sent about each record, and runs what a test wants to happen while a
/// step is on its way.
/// </summary>
public sealed class TestFollowUpHandler : IFollowUpKindHandler
{
    /// <summary>
    /// The name of the test kind.
    /// </summary>
    public const string Kind = "IntegrationFollowUp";

    /// <summary>
    /// The name of the kind the access tests use, so that the list can be narrowed to their follow-ups.
    /// </summary>
    public const string AccessKind = "AccessFollowUp";

    /// <summary>
    /// The name of the kind whose send window a test changes.
    /// </summary>
    public const string WindowKind = "WindowFollowUp";

    private static readonly ConcurrentDictionary<string, int> _sent = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, Func<FollowUp, Task>> _whileSending = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets how many steps were sent about a record.
    /// </summary>
    /// <param name="subjectId">The record's id.</param>
    /// <returns>The number of steps.</returns>
    public static int SentAbout(string subjectId)
        => _sent.GetValueOrDefault(subjectId);

    /// <summary>
    /// Runs an action once, while the next step about a record is being sent.
    /// </summary>
    /// <param name="subjectId">The record's id.</param>
    /// <param name="action">The action.</param>
    public static void WhileSending(string subjectId, Func<FollowUp, Task> action)
        => _whileSending[subjectId] = action;

    /// <inheritdoc/>
    public async Task<FollowUpStepResult> SendAsync(FollowUpStepContext context, CancellationToken cancellationToken = default)
    {
        var subjectId = context.FollowUp.Subject.Id;

        if (_whileSending.TryRemove(subjectId, out var action))
        {
            await action(context.FollowUp);
        }

        _sent.AddOrUpdate(subjectId, 1, (_, count) => count + 1);

        return FollowUpStepResult.Sent();
    }
}

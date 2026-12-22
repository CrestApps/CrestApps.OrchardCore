using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;

namespace CrestApps.OrchardCore.FollowUps.IntegrationTests;

/// <summary>
/// Who may see the made-up records: the administrator sees all of them, and anyone else those whose id does not start
/// with <c>hidden</c>. Nobody may see a deleted one, as with every module's own records.
/// </summary>
public sealed class TestRecordAccess : ITimelineAccessProvider
{
    /// <summary>
    /// The kind of the made-up records.
    /// </summary>
    public const string RecordKind = "TestRecord";

    /// <inheritdoc/>
    public string SubjectKind => RecordKind;

    /// <inheritdoc/>
    public Task<bool> CanViewAsync(ClaimsPrincipal user, RecordRef subject, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => Task.FromResult(!TestRecordSource.IsDeleted(subject.Id) &&
            (user.Identity?.Name == TestSiteLogin.UserName || !subject.Id.StartsWith("hidden", StringComparison.Ordinal)));

    /// <inheritdoc/>
    public Task<bool> CanAddAsync(ClaimsPrincipal user, RecordRef subject, string kind, TimelineVisibility visibility, CancellationToken cancellationToken = default)
        => Task.FromResult(false);
}

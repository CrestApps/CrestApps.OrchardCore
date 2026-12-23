using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;

namespace CrestApps.OrchardCore.Tests.AchOrigination;

/// <summary>
/// Records the changes to ACH files, returns and notices it is told about.
/// </summary>
internal sealed class RecordingAchOriginationObserver : IAchOriginationObserver
{
    public List<AchFileChangeKind> Files { get; } = [];

    public List<AchReturnItemChange> Items { get; } = [];

    public Task OnFileChangedAsync(AchFileChange change, CancellationToken cancellationToken = default)
    {
        Files.Add(change.Kind);

        return Task.CompletedTask;
    }

    public Task OnReturnItemChangedAsync(AchReturnItemChange change, CancellationToken cancellationToken = default)
    {
        Items.Add(change);

        return Task.CompletedTask;
    }
}

using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;
using OrchardCore.BackgroundTasks;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

/// <summary>
/// Turns every background task off in a site that was restored, until a person lets it work by itself again. Its reminders,
/// queued e-mails, webhooks and payments of the time since then were sent or taken already. What the tasks were set to
/// before comes back with that, as nothing is saved.
/// </summary>
internal sealed class HeldBackgroundTaskSettingsProvider : IBackgroundTaskSettingsProvider
{
    /// <inheritdoc/>
    public IChangeToken ChangeToken { get; } = NullChangeToken.Singleton;

    /// <inheritdoc/>
    public Task<BackgroundTaskSettings> GetSettingsAsync(IBackgroundTask task)
    {
        var settings = task.GetDefaultSettings();
        settings.Enable = false;

        return Task.FromResult(settings);
    }
}

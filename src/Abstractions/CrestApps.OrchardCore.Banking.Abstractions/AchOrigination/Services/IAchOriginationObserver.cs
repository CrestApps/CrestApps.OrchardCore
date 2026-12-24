using CrestApps.OrchardCore.Banking.AchOrigination.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Services;

/// <summary>
/// Hears of bank files, returns and notices of change. It is called in the unit of work that saves the change, so what it
/// writes is saved with it; work outside the database, such as starting a workflow, waits until that is done.
/// </summary>
public interface IAchOriginationObserver
{
    /// <summary>
    /// Called when something happened to a bank file.
    /// </summary>
    /// <param name="change">What happened.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnFileChangedAsync(AchFileChange change, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when a return or notice of change was received, applied or reviewed.
    /// </summary>
    /// <param name="change">What happened.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnReturnItemChangedAsync(AchReturnItemChange change, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

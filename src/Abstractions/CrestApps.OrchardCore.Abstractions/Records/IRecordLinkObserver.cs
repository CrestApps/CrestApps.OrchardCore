namespace CrestApps.OrchardCore.Records;

/// <summary>
/// Hears about the record links people make and remove through <see cref="IRecordLinkService"/>, such as the
/// workflow events. Register it with <see cref="RecordsServiceCollectionExtensions.AddRecordLinkObserver{TObserver}"/>.
/// </summary>
public interface IRecordLinkObserver
{
    /// <summary>
    /// Called after a new link is stored in the unit of work.
    /// </summary>
    /// <param name="link">The link.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task LinkedAsync(RecordLink link, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called after a link is removed in the unit of work.
    /// </summary>
    /// <param name="link">The link.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task UnlinkedAsync(RecordLink link, CancellationToken cancellationToken = default);
}

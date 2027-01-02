using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Omnichannel.Core.Models;

/// <summary>
/// Provides contextual information to an <c>IActivityBatchLoader</c> while it loads a batch.
/// </summary>
public sealed class ActivityBatchLoadContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ActivityBatchLoadContext"/> class.
    /// </summary>
    /// <param name="batch">The batch being loaded. It is already transitioned to the loading state.</param>
    /// <param name="loaderId">The identifier of the user that initiated the load.</param>
    /// <param name="loaderUserName">The username of the user that initiated the load.</param>
    public ActivityBatchLoadContext(
        OmnichannelActivityBatch batch,
        string loaderId,
        string loaderUserName)
    {
        Batch = batch;
        LoaderId = loaderId;
        LoaderUserName = loaderUserName;
    }

    /// <summary>
    /// Gets the batch being loaded.
    /// </summary>
    public OmnichannelActivityBatch Batch { get; }

    /// <summary>
    /// Gets the identifier of the user that initiated the load.
    /// </summary>
    public string LoaderId { get; }

    /// <summary>
    /// Gets the username of the user that initiated the load.
    /// </summary>
    public string LoaderUserName { get; }

    /// <summary>
    /// Gets a value indicating whether the load carries on from <see cref="OmnichannelActivityBatch.LoadCursor"/> with
    /// the counts it had, because an earlier run of it stopped part-way.
    /// </summary>
    public bool IsResume { get; init; }

    /// <summary>
    /// Gets a value indicating whether the load only counts what it would do: it applies every filter and fills in the
    /// batch's counts, but creates, queues and saves nothing.
    /// </summary>
    public bool IsPreview { get; init; }

    /// <summary>
    /// Gets or sets why the load stopped without loading, when it did, in words the operator can act on.
    /// </summary>
    public string StopReason { get; set; }

    /// <summary>
    /// Gets or sets what is told about each record a preview would load: the contact and the activity it would get. It
    /// answers whether the preview goes on to the next record. A preview that is a resume starts after the batch's
    /// <see cref="OmnichannelActivityBatch.LoadCursor"/> and keeps its counts, so a list can be read in pages.
    /// </summary>
    public Func<ContentItem, OmnichannelActivity, bool> OnPreviewed { get; init; }
}

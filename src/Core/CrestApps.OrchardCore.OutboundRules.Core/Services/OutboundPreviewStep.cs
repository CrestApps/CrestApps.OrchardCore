using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Checks the contacts of the campaigns somebody asked about, a page at a time, as if every rule enforced. Nobody is
/// contacted and no attempt is counted.
/// </summary>
public sealed class OutboundPreviewStep : IResumableStep
{
    /// <summary>
    /// The name of the step.
    /// </summary>
    public const string StepName = "OutboundRules.CampaignPreviews";

    private const int PageSize = 500;

    private static readonly TimeSpan _runTime = TimeSpan.FromSeconds(50);

    private readonly OutboundPreviews _previews;
    private readonly OutboundNumberCheck _check;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundPreviewStep"/> class.
    /// </summary>
    /// <param name="previews">The checks.</param>
    /// <param name="check">Checks one contact.</param>
    /// <param name="timeProvider">Measures how long a run takes.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundPreviewStep(
        OutboundPreviews previews,
        OutboundNumberCheck check,
        TimeProvider timeProvider,
        ILogger<OutboundPreviewStep> logger,
        IStringLocalizer<OutboundPreviewStep> stringLocalizer)
    {
        _previews = previews;
        _check = check;
        _timeProvider = timeProvider;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var started = _timeProvider.GetTimestamp();

        while (context.Data.Count > 0 && _timeProvider.GetElapsedTime(started) < _runTime)
        {
            var itemId = context.Data.Keys.First();

            if (!await ContinueAsync(itemId, cancellationToken))
            {
                context.Data.Remove(itemId);
            }
        }

        return context.Data.Count == 0;
    }

    private async Task<bool> ContinueAsync(string itemId, CancellationToken cancellationToken)
    {
        var preview = await _previews.ContinueAsync(itemId, async preview =>
        {
            try
            {
                await CheckPageAsync(preview, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "The contacts of the campaign '{SubjectId}' ({SourceKey}) couldn't be checked against the outbound rules.", preview.SubjectId, preview.SourceKey);

                preview.State = OutboundPreviewState.Failed;
                preview.Problem = S["Something went wrong. Try again, and look in the site's log when it happens again."];
            }
        }, cancellationToken);

        return preview?.State == OutboundPreviewState.Running;
    }

    private async Task CheckPageAsync(OutboundPreview preview, CancellationToken cancellationToken)
    {
        var page = _previews.GetSource(preview.SourceKey) is { } source
            ? await source.GetPageAsync(preview.SubjectId, preview.Cursor, PageSize, cancellationToken)
            : new OutboundPreviewPage { Problem = S["This kind of campaign can't be checked any more."] };

        if (!string.IsNullOrEmpty(page.Problem))
        {
            preview.State = OutboundPreviewState.Failed;
            preview.Problem = page.Problem;

            return;
        }

        foreach (var contact in page.Contacts)
        {
            preview.Add(contact, await _check.CheckAsync(contact.Request, asIfEnforced: true, cancellationToken));
        }

        preview.Cursor = page.NextCursor;

        if (string.IsNullOrEmpty(page.NextCursor))
        {
            preview.State = OutboundPreviewState.Done;
        }
    }
}

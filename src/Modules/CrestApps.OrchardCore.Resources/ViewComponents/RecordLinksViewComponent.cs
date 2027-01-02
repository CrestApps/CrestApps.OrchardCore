using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Resources.ViewComponents;

/// <summary>
/// Lists the links of any record, in both directions, with the kind read from that record and the linked record's
/// title. Other modules invoke it by name (<c>RecordLinks</c>) from their views with the record's kind and id. Links to
/// records the person may not view are left out.
/// </summary>
public sealed class RecordLinksViewComponent : ViewComponent
{
    private readonly IRecordLinkService _links;
    private readonly IRecordDirectory _directory;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly RecordLinkOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinksViewComponent"/> class.
    /// </summary>
    /// <param name="links">The record link service.</param>
    /// <param name="directory">The record directory, for the linked records' titles.</param>
    /// <param name="localizerFactory">The localizer factory, to name the kinds.</param>
    /// <param name="options">The registered link kinds.</param>
    public RecordLinksViewComponent(
        IRecordLinkService links,
        IRecordDirectory directory,
        IStringLocalizerFactory localizerFactory,
        IOptions<RecordLinkOptions> options)
    {
        _links = links;
        _directory = directory;
        _localizerFactory = localizerFactory;
        _options = options.Value;
    }

    /// <summary>
    /// Renders the links of a record.
    /// </summary>
    /// <param name="kind">The record's kind.</param>
    /// <param name="id">The record's id.</param>
    /// <param name="title">The heading, or <see langword="null"/> for none.</param>
    /// <returns>The view; it says when the record has no links.</returns>
    public async Task<IViewComponentResult> InvokeAsync(string kind, string id, string title = null)
    {
        var record = new RecordRef(kind, id);

        if (record.IsEmpty)
        {
            return Content(string.Empty);
        }

        var links = await _links.GetLinksAsync(record, HttpContext.User, HttpContext.RequestAborted);
        var summaries = await _directory.GetSummariesAsync(links.Select(link => link.Record), HttpContext.RequestAborted);

        return View(new RecordLinksViewModel
        {
            Title = title,
            Links = [.. links.Select(link => new RecordLinkItemViewModel
            {
                Record = link.Record,
                Kind = link.Kind,
                KindDisplayName = _options.Find(link.Kind)?.DisplayName is { } name ? _localizerFactory.Localize(name).Value : link.Kind,
                RecordKindDisplayName = _directory.GetSource(link.Record.Kind)?.DisplayName is { } kindName ? _localizerFactory.Localize(kindName).Value : link.Record.Kind,
                Title = summaries.TryGetValue(link.Record, out var summary) && !string.IsNullOrEmpty(summary.Title) ? summary.Title : link.Record.Id,
                Description = summary?.Description,
                Url = summary?.AdminUrl,
                CreatedUtc = DateTime.SpecifyKind(link.Link.CreatedUtc, DateTimeKind.Utc),
            })],
        });
    }
}

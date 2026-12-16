using CrestApps.OrchardCore.ContentAccessControl.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentFields.ViewModels;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl.ContentFields;

/// <summary>
/// Leaves out of a displayed content picker field the items the reader may not open. Orchard Core's display template
/// loads the picked items by their ids with no check, so before it renders, the field's ids are checked against
/// <c>ContentAccessRoleIndex</c> in one query and the shape gets a copy of the field holding only the allowed ones, in
/// the order they were picked. The item itself is not changed, and the editor (another shape) still shows every pick.
/// When the check fails, the field is shown empty: Orchard Core logs and swallows an error here and would render it.
/// </summary>
internal sealed class RestrictedContentPickerShapeEvents : IShapeDisplayEvents
{
    private readonly IContentAccessQueryFilter _filter;
    private readonly ILogger _logger;

    public RestrictedContentPickerShapeEvents(IContentAccessQueryFilter filter, ILogger<RestrictedContentPickerShapeEvents> logger)
    {
        _filter = filter;
        _logger = logger;
    }

    public async Task DisplayingAsync(ShapeDisplayContext context)
    {
        if (context?.Shape is not DisplayContentPickerFieldViewModel model || model.Field?.ContentItemIds is not { Length: > 0 } ids)
        {
            return;
        }

        IReadOnlySet<string> hidden;

        try
        {
            hidden = await _filter.GetHiddenAsync(ids, _filter.GetReader());
        }
        catch (Exception ex) when (!ex.IsFatal())
        {
            _logger.LogError(ex, "The items of a content picker field could not be checked against the reader's roles; the field is shown empty.");
            model.Field = new ContentPickerField { ContentItemIds = [] };

            return;
        }

        if (hidden.Count == 0)
        {
            return;
        }

        model.Field = new ContentPickerField
        {
            ContentItemIds = [.. ids.Where(id => !hidden.Contains(id))],
        };
    }

    public Task DisplayedAsync(ShapeDisplayContext context)
        => Task.CompletedTask;

    public Task DisplayingFinalizedAsync(ShapeDisplayContext context)
        => Task.CompletedTask;
}

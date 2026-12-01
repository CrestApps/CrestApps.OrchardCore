using CrestApps.OrchardCore.ContentAccessControl.Services;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentFields.ViewModels;
using OrchardCore.DisplayManagement.Implementation;

namespace CrestApps.OrchardCore.ContentAccessControl.ContentFields;

/// <summary>
/// Leaves out of a displayed content picker field the items the reader may not open. Orchard Core's display template
/// loads the picked items by their ids with no check, so before it renders, the field's ids are checked against
/// <c>ContentAccessRoleIndex</c> in one query and the shape gets a copy of the field holding only the allowed ones, in
/// the order they were picked. The item itself is not changed, and the editor (another shape) still shows every pick.
/// </summary>
internal sealed class RestrictedContentPickerShapeEvents : IShapeDisplayEvents
{
    private readonly IContentAccessQueryFilter _filter;

    public RestrictedContentPickerShapeEvents(IContentAccessQueryFilter filter)
    {
        _filter = filter;
    }

    public async Task DisplayingAsync(ShapeDisplayContext context)
    {
        if (context?.Shape is not DisplayContentPickerFieldViewModel model || model.Field?.ContentItemIds is not { Length: > 0 } ids)
        {
            return;
        }

        var hidden = await _filter.GetHiddenAsync(ids, _filter.GetReader());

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

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Implementation;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Sends the <see cref="ChatImageContentSecurityPolicy"/> when a shape that renders chat is displayed
/// (<see cref="ChatImageContentSecurityPolicyShapeOptions"/>). Orchard Core raises the displaying event for every shape
/// before it serves a cached copy of it, so a chat widget whose shape is cached still sends the header, which a call from
/// the chat's own view could not: a cached shape doesn't run its view.
/// </summary>
/// <remarks>
/// The page's views and shapes are rendered into a buffer before the response starts, so the header is added in time.
/// </remarks>
public sealed class ChatImageContentSecurityPolicyShapeEvents : IShapeDisplayEvents
{
    private readonly ChatImageContentSecurityPolicy _policy;
    private readonly ChatImageContentSecurityPolicyShapeOptions _shapes;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChatImageContentSecurityPolicyShapeEvents"/> class.
    /// </summary>
    /// <param name="policy">The policy.</param>
    /// <param name="shapes">The shapes that render chat.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    public ChatImageContentSecurityPolicyShapeEvents(
        ChatImageContentSecurityPolicy policy,
        IOptions<ChatImageContentSecurityPolicyShapeOptions> shapes,
        IHttpContextAccessor httpContextAccessor)
    {
        _policy = policy;
        _shapes = shapes.Value;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc/>
    public Task DisplayingAsync(ShapeDisplayContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (_policy.IsEnabled &&
            _httpContextAccessor.HttpContext is { } httpContext &&
            RendersChat(context.Shape))
        {
            _policy.Apply(httpContext);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task DisplayingFinalizedAsync(ShapeDisplayContext context)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public Task DisplayedAsync(ShapeDisplayContext context)
        => Task.CompletedTask;

    private bool RendersChat(IShape shape)
    {
        if (shape?.Metadata is not { } metadata)
        {
            return false;
        }

        if (metadata.Type is { } type && _shapes.ShapeTypes.Contains(type))
        {
            return true;
        }

        // A content item renders its chat in its full display, which a widget in a layer uses too; a summary, such as a
        // row of the content items list, does not.
        return _shapes.ContentTypes.Count > 0 &&
            (string.IsNullOrEmpty(metadata.DisplayType) || string.Equals(metadata.DisplayType, "Detail", StringComparison.OrdinalIgnoreCase)) &&
            shape.Properties.TryGetValue("ContentItem", out var value) &&
            value is ContentItem contentItem &&
            contentItem.ContentType is { } contentType &&
            _shapes.ContentTypes.Contains(contentType);
    }
}

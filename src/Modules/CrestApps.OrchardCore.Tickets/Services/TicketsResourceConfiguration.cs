using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// The styles of the ticket pages: the ticket list, and the ticket type's fields on the ticket page and the new ticket form.
/// The ticket boards use the board script and style of Boards.
/// </summary>
internal sealed class TicketsResourceConfiguration : IConfigureOptions<ResourceManagementOptions>
{
    /// <summary>
    /// The ticket list's style.
    /// </summary>
    public const string ListStyle = "CrestApps.OrchardCore.Tickets.List";

    /// <summary>
    /// The style of the ticket type's fields on the ticket page and the new ticket form.
    /// </summary>
    public const string FormStyle = "CrestApps.OrchardCore.Tickets.Form";

    private static readonly ResourceManifest _manifest;

    static TicketsResourceConfiguration()
    {
        _manifest = new ResourceManifest();

        _manifest
            .DefineStyle(ListStyle)
            .SetUrl(
                "~/CrestApps.OrchardCore.Tickets/styles/ticket-list.min.css",
                "~/CrestApps.OrchardCore.Tickets/styles/ticket-list.css")
            .SetVersion("1.0.0");

        _manifest
            .DefineStyle(FormStyle)
            .SetUrl(
                "~/CrestApps.OrchardCore.Tickets/styles/ticket-form.min.css",
                "~/CrestApps.OrchardCore.Tickets/styles/ticket-form.css")
            .SetVersion("1.0.0");
    }

    /// <inheritdoc/>
    public void Configure(ResourceManagementOptions options)
        => options.ResourceManifests.Add(_manifest);
}

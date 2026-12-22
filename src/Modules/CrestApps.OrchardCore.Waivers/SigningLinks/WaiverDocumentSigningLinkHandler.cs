using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Waivers.SigningLinks;

/// <summary>
/// Revokes the signing links of a deleted waiver, however it is deleted, so no one signs a waiver whose signature could no
/// longer be recorded. Waivers registers it, like every handler of its documents; without the signing links feature it
/// does nothing.
/// </summary>
internal sealed class WaiverDocumentSigningLinkHandler : CatalogEntryHandlerBase<WaiverDocument>
{
    internal readonly IStringLocalizer S;

    public WaiverDocumentSigningLinkHandler(IStringLocalizer<WaiverDocumentSigningLinkHandler> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override Task DeletedAsync(DeletedContext<WaiverDocument> context, CancellationToken cancellationToken = default)
    {
        var documentId = context.Model.ItemId;
        var reason = S["The waiver was deleted."].Value;

        // Once the deletion is saved, and in a scope of its own: revoking a request saves the session.
        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetService<IWaiverSigningLinkService>() is { } links
            ? links.RevokeOpenAsync(documentId, userId: null, reason)
            : Task.CompletedTask);

        return Task.CompletedTask;
    }
}

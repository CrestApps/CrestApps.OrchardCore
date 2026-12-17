using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContentTransfer.AI.Access;

/// <summary>
/// Checks the import or export entry a call names, as the actions of the Import and Export lists do. An import needs the
/// permission to import its content type, or the permission its record importer asks for. An export needs the permission to
/// export, and belongs to the user who made it.
/// </summary>
internal sealed class ContentTransferEntryPolicy : AIToolRecordPolicy<ContentTransferEntry>
{
    private readonly IContentTransferImportTargetResolver _importTargets;
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentTransferEntryPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="importTargets">The content types and records that can be imported.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public ContentTransferEntryPolicy(
        IAuthorizationService authorizationService,
        IContentTransferImportTargetResolver importTargets,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService)
    {
        _importTargets = importTargets;
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => ContentTransferPermissions.ImportContentFromFile;

    /// <summary>
    /// Determines whether a user may pick the tool: they may export, or import at least one content type or kind of record.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        if (await AuthorizationService.AuthorizeAsync(user, Permission) ||
            await AuthorizationService.AuthorizeAsync(user, ContentTransferPermissions.ExportContentFromFile) ||
            (await _importTargets.ListRecordImportersAsync(user)).Count > 0)
        {
            return true;
        }

        foreach (var definition in await _contentDefinitionManager.ListTypeDefinitionsAsync())
        {
            if (await AuthorizationService.AuthorizeAsync(user, Permission, (object)definition.Name))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    protected override async ValueTask<ContentTransferEntry> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return ReadEntryId(context) is { } entryId
            ? await ContentTransferAIToolBase.FindEntryAsync(context.Services, entryId, cancellationToken)
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentTransferEntry record)
    {
        if (record.Direction == ContentTransferDirection.Export)
        {
            return string.Equals(record.Owner, context.User.FindFirstValue(ClaimTypes.NameIdentifier), StringComparison.Ordinal) &&
                await AuthorizationService.AuthorizeAsync(context.User, ContentTransferPermissions.ExportContentFromFile);
        }

        // Records that are not content items, such as skills, keep the permission of their importer when the import is changed,
        // as on the Import list. Its details are on the page that asks for the import permission.
        return context.ToolName == SetContentImportStateTool.TheName && !string.IsNullOrEmpty(record.ContentType) && await _importTargets.FindAsync(record.ContentType) is IContentTransferRecordImporter importer
            ? await importer.AuthorizeAsync(context.User, AuthorizationService)
            : await AuthorizationService.AuthorizeAsync(context.User, Permission, (object)record.ContentType);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return ReadEntryId(context) is { } entryId
            ? $"The current user may not see or change an import or export with the ID '{entryId}'. Use listContentTransferEntries to find the right one."
            : "The entryId argument is required. Use listContentTransferEntries to find it.";
    }

    private static string ReadEntryId(AIToolAccessContext context)
    {
        return ContentTransferAIToolBase.ReadString(context.Arguments, "entryId");
    }
}

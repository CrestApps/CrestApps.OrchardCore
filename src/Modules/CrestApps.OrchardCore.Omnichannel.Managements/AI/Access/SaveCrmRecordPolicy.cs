using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI.Access;

/// <summary>
/// Checks who may create or change a lead, opportunity or contact, as the content editor does: somebody who may edit and
/// publish it, and correct it when it is a converted lead. The records a call links to it have to be theirs to view.
/// </summary>
internal sealed class SaveCrmRecordPolicy : AIToolPermissionPolicy
{
    private static readonly string[] _links = ["accountId", "primaryContactId"];

    private readonly IContentManager _contentManager;
    private readonly CrmRecordTypes _types;
    private readonly CrmRecordEditRules _rules;

    /// <summary>
    /// Initializes a new instance of the <see cref="SaveCrmRecordPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="types">The CRM's content types.</param>
    /// <param name="rules">The rules of the CRM's editors.</param>
    public SaveCrmRecordPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        CrmRecordTypes types,
        CrmRecordEditRules rules)
        : base(authorizationService)
    {
        _contentManager = contentManager;
        _types = types;
        _rules = rules;
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.EditContent;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        foreach (var kind in SaveCrmRecordTool.Kinds)
        {
            foreach (var type in await _types.GetAsync(kind))
            {
                if (await MaySaveAsync(user, NewItem(user, type)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var name in _links)
        {
            if (AIModuleTools.ReadString(context.Arguments, name) is { } linkedId &&
                (await _contentManager.GetAsync(linkedId, VersionOptions.Published) is not { } linked ||
                    !await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.ViewContent, linked)))
            {
                return AIToolAccessDecision.Refuse($"The current user sees no record with the ID '{linkedId}' given in {name}. Find it with listCrmRecords.");
            }
        }

        if (AIModuleTools.ReadString(context.Arguments, "id") is not { } id)
        {
            return await AuthorizeNewAsync(context);
        }

        var item = await _contentManager.GetAsync(id, VersionOptions.Latest);

        if (item is null || !SaveCrmRecordTool.Kinds.Contains(await _types.FindKindAsync(item.ContentType)) || !await MaySaveAsync(context.User, item))
        {
            return AIToolAccessDecision.Refuse($"The current user may change no lead, opportunity or contact with the ID '{id}'. Find it with listCrmRecords.");
        }

        return item.TryGet<LeadPart>(out var lead) && await _rules.CheckConvertedLeadAsync(lead, context.User) is { } refusal
            ? AIToolAccessDecision.Refuse(refusal.Value)
            : AIToolAccessDecision.Allow(item);
    }

    private async Task<AIToolAccessDecision> AuthorizeNewAsync(AIToolAccessContext context)
    {
        var (type, problem) = await SaveCrmRecordTool.FindTypeAsync(_types, context.Arguments);

        return problem is not null
            ? AIToolAccessDecision.Refuse(problem)
            : await MaySaveAsync(context.User, NewItem(context.User, type))
                ? AIToolAccessDecision.Allow()
                : AIToolAccessDecision.Refuse($"The current user may not create records of the type {type}.");
    }

    private async Task<bool> MaySaveAsync(ClaimsPrincipal user, ContentItem item)
        => await AuthorizationService.AuthorizeAsync(user, CommonPermissions.EditContent, item)
            && await AuthorizationService.AuthorizeAsync(user, CommonPermissions.PublishContent, item);

    private static ContentItem NewItem(ClaimsPrincipal user, string contentType)
        => new() { ContentType = contentType, Owner = user?.FindFirstValue(ClaimTypes.NameIdentifier) };
}

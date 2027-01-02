using System.Security.Claims;
using CrestApps.OrchardCore.Accounts.Models;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Lists.Indexes;
using YesSql;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// One child account on its parent's page, with its health as the viewer may see it.
/// </summary>
/// <param name="AccountId">The child account's content item id.</param>
/// <param name="Name">The child account's name.</param>
/// <param name="Health">The child account's health.</param>
internal sealed record AccountRollUpRow(string AccountId, string Name, AccountHealth Health);

/// <summary>
/// Reads the accounts directly under an account.
/// </summary>
internal interface IAccountChildAccounts
{
    /// <summary>
    /// Lists up to <paramref name="take"/> accounts whose parent is <paramref name="parentId"/>.
    /// </summary>
    Task<IReadOnlyList<ContentItem>> ListAsync(string parentId, int take, CancellationToken cancellationToken = default);
}

/// <summary>
/// The parent account's roll-up: its child accounts the viewer may view, each with its health (open tickets,
/// receivables and the other signals), computed from the data the viewer may see.
/// </summary>
internal sealed class AccountRollUpService
{
    /// <summary>
    /// The most child accounts the roll-up reads.
    /// </summary>
    public const int MaxChildren = 50;

    private readonly IAccountChildAccounts _children;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAccountHealthService _health;

    public AccountRollUpService(
        IAccountChildAccounts children,
        IAuthorizationService authorizationService,
        IAccountHealthService health)
    {
        _children = children;
        _authorizationService = authorizationService;
        _health = health;
    }

    public async Task<IReadOnlyList<AccountRollUpRow>> GetChildrenAsync(string parentId, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(parentId) || viewer is null)
        {
            return [];
        }

        var rows = new List<AccountRollUpRow>();

        foreach (var child in await _children.ListAsync(parentId, MaxChildren, cancellationToken))
        {
            // A child account the viewer may not view isn't named, counted or scored on its parent's page.
            if (!await _authorizationService.AuthorizeAsync(viewer, CommonPermissions.ViewContent, child))
            {
                continue;
            }

            rows.Add(new AccountRollUpRow(child.ContentItemId, child.DisplayText, await _health.GetHealthAsync(child.ContentItemId, viewer, cancellationToken)));
        }

        return [.. rows.OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}

/// <summary>
/// Reads child accounts from the list the parent account holds them in.
/// </summary>
internal sealed class ContainedChildAccounts : IAccountChildAccounts
{
    private readonly ISession _session;
    private readonly IContentManager _contentManager;

    public ContainedChildAccounts(ISession session, IContentManager contentManager)
    {
        _session = session;
        _contentManager = contentManager;
    }

    public async Task<IReadOnlyList<ContentItem>> ListAsync(string parentId, int take, CancellationToken cancellationToken = default)
    {
        var ids = (await _session.QueryIndex<ContainedPartIndex>(index => index.ListContentItemId == parentId)
            .Take(take * 2)
            .ListAsync(cancellationToken))
            .Select(index => index.ContentItemId)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (ids.Count == 0)
        {
            return [];
        }

        return [.. (await _contentManager.GetAsync(ids, VersionOptions.Latest))
            .Where(item => item is not null && item.Has<AccountPart>())
            .Take(take)];
    }
}

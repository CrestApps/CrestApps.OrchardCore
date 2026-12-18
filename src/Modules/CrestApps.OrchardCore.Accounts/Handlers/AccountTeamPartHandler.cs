using CrestApps.OrchardCore.Accounts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Records;
using YesSql;

namespace CrestApps.OrchardCore.Accounts.Handlers;

/// <summary>
/// Keeps an account's owner and team as they are stored when a signed-in user without
/// <see cref="AccountsPermissions.ManageAccountTeams"/> saves the account some other way than its editor, such as through
/// Orchard Core's content API or an import: the team editor already ignores such a user's team, and editing the account
/// must not change who looks after it by another route. Saves made without a signed-in user, such as a setup recipe or
/// a background task, are left alone.
/// </summary>
internal sealed class AccountTeamPartHandler : ContentPartHandler<AccountTeamPart>
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IStore _store;

    public AccountTeamPartHandler(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStore store)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _store = store;
    }

    public override Task CreatingAsync(CreateContentContext context, AccountTeamPart part)
        => KeepStoredTeamAsync(context.ContentItem, part);

    public override Task UpdatingAsync(UpdateContentContext context, AccountTeamPart part)
        => KeepStoredTeamAsync(context.ContentItem, part);

    public override Task ImportingAsync(ImportContentContext context, AccountTeamPart part)
        => KeepStoredTeamAsync(context.ContentItem, part);

    private async Task KeepStoredTeamAsync(ContentItem account, AccountTeamPart part)
    {
        if (account is null ||
            _httpContextAccessor.HttpContext?.User is not { Identity.IsAuthenticated: true } user ||
            await _authorizationService.AuthorizeAsync(user, AccountsPermissions.ManageAccountTeams))
        {
            return;
        }

        var stored = await GetStoredTeamAsync(account.ContentItemId);
        var ownerId = stored?.OwnerStaffId;
        var teamIds = stored?.TeamStaffIds ?? [];

        if (string.Equals(part.OwnerStaffId, ownerId, StringComparison.Ordinal) &&
            (part.TeamStaffIds ?? []).SequenceEqual(teamIds, StringComparer.Ordinal))
        {
            return;
        }

        part.OwnerStaffId = ownerId;
        part.TeamStaffIds = [.. teamIds];
        account.Apply(part);
    }

    // The team as committed before this request: read in a session of its own, so the change being saved is not seen.
    private async Task<AccountTeamPart> GetStoredTeamAsync(string accountId)
    {
        if (string.IsNullOrEmpty(accountId))
        {
            return null;
        }

        await using var session = _store.CreateSession();

        var stored = await session
            .Query<ContentItem, ContentItemIndex>(index => index.ContentItemId == accountId && index.Latest)
            .FirstOrDefaultAsync();

        return stored is not null && stored.TryGet<AccountTeamPart>(out var part) ? part : null;
    }
}

using CrestApps.OrchardCore.Accounts.Indexes;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using YesSql;

namespace CrestApps.OrchardCore.Accounts.Handlers;

/// <summary>
/// Links each member to the account's contact with the member's email, when exactly one contact has it, each time the
/// account is saved. A member whose contact left the account, or whose email changed, loses the link. The contacts are
/// found by the registered <see cref="IAccountContactFinder"/>s; with none, no member is linked.
/// <para>
/// It also keeps the role of <see cref="AccountMembersOptions.AdministratorRoleName"/> on the account's admins: before a
/// save it notes who the account's members were, and after it asks <see cref="AccountAdministratorRoles"/> to set the role
/// of each of them and of each member now, so a member who left or stopped being an admin loses it.
/// </para>
/// </summary>
internal sealed class AccountMembersPartHandler : ContentPartHandler<AccountMembersPart>
{
    private readonly IEnumerable<IAccountContactFinder> _contactFinders;
    private readonly IServiceProvider _serviceProvider;

    // The users who were members of each account before it was saved in this scope, read from the member index before
    // the save writes it again.
    private readonly Dictionary<string, HashSet<string>> _membersBefore = new(StringComparer.Ordinal);

    public AccountMembersPartHandler(IEnumerable<IAccountContactFinder> contactFinders, IServiceProvider serviceProvider)
    {
        _contactFinders = contactFinders;
        _serviceProvider = serviceProvider;
    }

    public override async Task UpdatingAsync(UpdateContentContext context, AccountMembersPart part)
    {
        await NoteMembersAsync(context.ContentItem);

        if (part.Members is not { Count: > 0 } members)
        {
            return;
        }

        var accountId = context.ContentItem.ContentItemId;

        foreach (var member in members.Where(member => member is not null))
        {
            member.ContactContentItemId = await FindContactAsync(accountId, member.Email);
        }

        context.ContentItem.Apply(part);
    }

    public override Task UpdatedAsync(UpdateContentContext context, AccountMembersPart part)
        => context.ContentItem.Published ? SyncRolesAsync(context.ContentItem, part) : Task.CompletedTask;

    public override Task PublishingAsync(PublishContentContext context, AccountMembersPart part)
        => NoteMembersAsync(context.ContentItem);

    public override Task PublishedAsync(PublishContentContext context, AccountMembersPart part)
        => SyncRolesAsync(context.ContentItem, part);

    public override Task UnpublishingAsync(PublishContentContext context, AccountMembersPart part)
        => NoteMembersAsync(context.ContentItem);

    public override Task UnpublishedAsync(PublishContentContext context, AccountMembersPart part)
        => SyncRolesAsync(context.ContentItem, part);

    public override Task RemovingAsync(RemoveContentContext context, AccountMembersPart part)
        => NoteMembersAsync(context.ContentItem);

    public override Task RemovedAsync(RemoveContentContext context, AccountMembersPart part)
        => SyncRolesAsync(context.ContentItem, part);

    public override Task ImportingAsync(ImportContentContext context, AccountMembersPart part)
        => NoteMembersAsync(context.ContentItem);

    public override Task ImportedAsync(ImportContentContext context, AccountMembersPart part)
        => SyncRolesAsync(context.ContentItem, part);

    public override Task CreatedAsync(CreateContentContext context, AccountMembersPart part)
        => context.ContentItem.Published ? SyncRolesAsync(context.ContentItem, part) : Task.CompletedTask;

    private async Task NoteMembersAsync(ContentItem account)
    {
        if (string.IsNullOrEmpty(account?.ContentItemId) || _membersBefore.ContainsKey(account.ContentItemId) || !HasRole())
        {
            return;
        }

        var accountId = account.ContentItemId;
        var rows = await _serviceProvider.GetRequiredService<ISession>()
            .QueryIndex<AccountMemberIndex>(index => index.AccountContentItemId == accountId)
            .ListAsync();

        _membersBefore[accountId] = rows.Select(row => row.UserId).Where(userId => !string.IsNullOrEmpty(userId)).ToHashSet(StringComparer.Ordinal);
    }

    private async Task SyncRolesAsync(ContentItem account, AccountMembersPart part)
    {
        if (string.IsNullOrEmpty(account?.ContentItemId) || !HasRole())
        {
            return;
        }

        var userIds = new HashSet<string>(StringComparer.Ordinal);

        if (_membersBefore.Remove(account.ContentItemId, out var before))
        {
            userIds.UnionWith(before);
        }

        userIds.UnionWith((part.Members ?? []).Select(member => member?.UserId).Where(userId => !string.IsNullOrEmpty(userId)));

        // Resolved here, not injected: the role grants reach the user manager, which constructs every user event
        // handler, and those reach the content manager that constructs this handler.
        var roles = _serviceProvider.GetRequiredService<AccountAdministratorRoles>();

        foreach (var userId in userIds)
        {
            await roles.SyncAsync(userId);
        }
    }

    private bool HasRole()
        => !string.IsNullOrWhiteSpace(_serviceProvider.GetService<IOptions<AccountMembersOptions>>()?.Value.AdministratorRoleName);

    private async Task<string> FindContactAsync(string accountId, string email)
    {
        foreach (var finder in _contactFinders)
        {
            if (await finder.FindContactByEmailAsync(accountId, email) is { Length: > 0 } contactId)
            {
                return contactId;
            }
        }

        return null;
    }
}

using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Accounts.AI;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Lists.Models;
using OrchardCore.Security.Permissions;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Accounts.AI;

/// <summary>
/// The account tools of the follow-up to PR 1334 (issue #1412, M7 and M9): an account is created or renamed and
/// published as its editor does, its e-mail domains are replaced as their editor reads them, a contact is placed in an
/// account as the Account picker does, and a signed-in member reaches only their own account's members and invitations,
/// never the invitation link.
/// </summary>
public sealed class AccountFollowUpToolTests
{
    private readonly List<string> _actions = [];
    private readonly ContentValidateResult _validation = new();
    private readonly ContentItem _account;
    private readonly ContentItem _contact;
    private readonly ContentItem _other;
    private readonly List<AccountInvitation> _invitations = [];
    private readonly List<AccountInvitationRequest> _invited = [];
    private ContentItem _created;

    public AccountFollowUpToolTests()
    {
        _account = new ContentItem { ContentItemId = "northwind", ContentItemVersionId = "v1", ContentType = "Account", DisplayText = "Northwind", Published = true, Latest = true };
        _account.Weld(new TitlePart { Title = "Northwind" });
        _account.Alter<AccountEmailDomainsPart>(part => part.Domains = ["northwind.example"]);
        _account.Alter<AccountMembersPart>(part => part.Members =
        [
            new AccountMember { UserId = AgentToolTestContext.UserId, UserName = "admin", Email = "admin@northwind.example", Role = AccountMemberRole.Admin },
            new AccountMember { UserId = "u-tom", UserName = "tom", Email = "tom@northwind.example", Role = AccountMemberRole.Member },
        ]);

        _other = new ContentItem { ContentItemId = "contoso", ContentItemVersionId = "c1", ContentType = "Account", DisplayText = "Contoso", Published = true, Latest = true };

        _contact = new ContentItem { ContentItemId = "contact-1", ContentItemVersionId = "k1", ContentType = "Contact", DisplayText = "Ana Diaz", Published = true, Latest = true };
    }

    [Fact]
    public async Task SaveAccount_CreatesAnAccountOfTheType_AndPublishesIt()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveAccountTool(), Build(), new() { ["name"] = "Fabrikam" }));

        // Assert
        Assert.True(json.GetProperty("created").GetBoolean());
        Assert.True(json.GetProperty("published").GetBoolean());
        Assert.Equal("Fabrikam", _created.DisplayText);
        Assert.Equal("Fabrikam", _created.Get<TitlePart>(nameof(TitlePart)).Title);
        Assert.Equal(AgentToolTestContext.UserId, _created.Owner);
        Assert.Equal(["validate", "create", "publish"], _actions);
    }

    [Fact]
    public async Task SaveAccount_RenamesAnAccount_AndRefusesAnUnknownTypeOrACallerWhoMayNotEdit()
    {
        // Act
        var renamed = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveAccountTool(), Build(), new() { ["contentItemId"] = "northwind", ["name"] = "Northwind Traders" }));
        var unknownType = await AgentToolTestContext.InvokeAsync(new SaveAccountTool(), Build(), new() { ["name"] = "X", ["accountType"] = "Article" });
        var notAllowed = await AgentToolTestContext.InvokeAsync(new SaveAccountTool(), Build(authorize: (permission, _) => permission.Name != CommonPermissions.EditContent.Name), new() { ["contentItemId"] = "northwind", ["name"] = "Y" });
        var notSignedIn = await AgentToolTestContext.InvokeAsync(new SaveAccountTool(), Build(signedIn: false), new() { ["name"] = "Z" });

        // Assert
        Assert.Equal("Northwind", renamed.GetProperty("previousName").GetString());
        Assert.Equal("Northwind Traders", _account.Get<TitlePart>(nameof(TitlePart)).Title);
        Assert.Equal("Northwind Traders", _account.DisplayText);
        Assert.StartsWith("Nothing was created: 'Article' is not an account type.", unknownType, StringComparison.Ordinal);
        Assert.Equal(AccountsAIToolBase.NotAllowedMessage, notAllowed);
        Assert.Equal(AccountsAIToolBase.NotAllowedMessage, notSignedIn);
    }

    [Fact]
    public async Task SetAccountEmailDomains_ReplacesTheList_AsTheEditorReadsIt()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SetAccountEmailDomainsTool(), Build(), new()
        {
            ["contentItemId"] = "northwind",
            ["domains"] = new[] { "Northwind-Traders.example", "sales@northwind-traders.example", "nw.example, nwt.example" },
        }));

        // Assert
        Assert.Equal(["northwind-traders.example", "nw.example", "nwt.example"], _account.Get<AccountEmailDomainsPart>(nameof(AccountEmailDomainsPart)).Domains);
        Assert.Equal("northwind.example", Assert.Single(json.GetProperty("removed").EnumerateArray()).GetString());
        Assert.True(json.GetProperty("published").GetBoolean());
    }

    [Fact]
    public async Task SetAccountEmailDomains_RefusesWhatIsNotADomain_AndWhatTheAccountRulesRefuse()
    {
        // Arrange
        _validation.Fail(new System.ComponentModel.DataAnnotations.ValidationResult("Another account already lists contoso.example."));

        // Act
        var notADomain = await AgentToolTestContext.InvokeAsync(new SetAccountEmailDomainsTool(), Build(), new() { ["contentItemId"] = "northwind", ["domains"] = new[] { "localhost" } });
        var claimed = await AgentToolTestContext.InvokeAsync(new SetAccountEmailDomainsTool(), Build(), new() { ["contentItemId"] = "northwind", ["domains"] = new[] { "contoso.example" } });

        // Assert
        Assert.StartsWith("Nothing was changed: 'localhost' is not an e-mail domain.", notADomain, StringComparison.Ordinal);
        Assert.Contains("Another account already lists contoso.example.", claimed, StringComparison.Ordinal);
        Assert.DoesNotContain("publish", _actions);
    }

    [Fact]
    public async Task SetRecordAccount_PlacesAContactInAnAccount_MovesIt_AndTakesItOut()
    {
        // Act
        var placed = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SetRecordAccountTool(), Build(), new() { ["contentItemId"] = "contact-1", ["accountId"] = "northwind" }));
        var placedIn = _contact.Get<ContainedPart>(nameof(ContainedPart)).ListContentItemId;
        _contact.Alter<ContainedPart>(part => part.Order = 7);
        await AgentToolTestContext.InvokeAsync(new SetRecordAccountTool(), Build(), new() { ["contentItemId"] = "contact-1", ["accountId"] = "contoso" });
        var moved = _contact.Get<ContainedPart>(nameof(ContainedPart));
        var movedTo = moved.ListContentItemId;
        var order = moved.Order;
        await AgentToolTestContext.InvokeAsync(new SetRecordAccountTool(), Build(), new() { ["contentItemId"] = "contact-1", ["accountId"] = "" });

        // Assert
        Assert.True(placed.GetProperty("changed").GetBoolean());
        Assert.Equal("northwind", placedIn);
        Assert.Equal("contoso", movedTo);
        Assert.Equal(0, order);
        Assert.False(_contact.Has<ContainedPart>());
    }

    [Fact]
    public async Task SetRecordAccount_RefusesAnAccountTheCallerMayNotSee_ATypeNoAccountHolds_AndAnotherList()
    {
        // Arrange
        var hidden = Build(authorize: (permission, resource) => !(permission.Name == CommonPermissions.ViewContent.Name && resource is ContentItem { ContentItemId: "contoso" }));
        var listed = new ContentItem { ContentItemId = "contact-2", ContentType = "Contact", DisplayText = "Bo", Latest = true, Published = true };
        listed.Alter<ContainedPart>(part =>
        {
            part.ListContentItemId = "blog";
            part.ListContentType = "Blog";
        });
        _extra["contact-2"] = listed;

        // Act
        var unseen = await AgentToolTestContext.InvokeAsync(new SetRecordAccountTool(), hidden, new() { ["contentItemId"] = "contact-1", ["accountId"] = "contoso" });
        var notAChild = await AgentToolTestContext.InvokeAsync(new SetRecordAccountTool(), Build(), new() { ["contentItemId"] = "northwind", ["accountId"] = "contoso" });
        var otherList = await AgentToolTestContext.InvokeAsync(new SetRecordAccountTool(), Build(), new() { ["contentItemId"] = "contact-2", ["accountId"] = "contoso" });
        var notAllowed = await AgentToolTestContext.InvokeAsync(new SetRecordAccountTool(), Build(authorize: (permission, _) => permission.Name != CommonPermissions.EditContent.Name), new() { ["contentItemId"] = "contact-1", ["accountId"] = "contoso" });

        // Assert
        Assert.StartsWith("Nothing was changed: no account you may see has the id 'contoso'.", unseen, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was changed: a Account can't belong to an account.", notAChild, StringComparison.Ordinal);
        Assert.Contains("which is not an account", otherList, StringComparison.Ordinal);
        Assert.Equal(AccountsAIToolBase.NotAllowedMessage, notAllowed);
        Assert.False(_contact.Has<ContainedPart>());
    }

    [Fact]
    public async Task ListMyAccountMembers_ShowsAnAdminTheMembersAndWaitingInvitations_AndAMemberOnlyTheMembers()
    {
        // Arrange
        _invitations.Add(new AccountInvitation { ItemId = "i-1", AccountId = "northwind", Email = "new@northwind.example", State = AccountInvitationState.Pending, TokenHash = "hash", ExpiresUtc = DateTime.UtcNow.AddDays(10) });
        _invitations.Add(new AccountInvitation { ItemId = "i-2", AccountId = "northwind", Email = "old@northwind.example", State = AccountInvitationState.Accepted });

        // Act
        var asAdmin = await AgentToolTestContext.InvokeAsync(new ListMyAccountMembersTool(), Build(), new());
        _account.Alter<AccountMembersPart>(part => part.Members[0].Role = AccountMemberRole.Member);
        var asMember = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ListMyAccountMembersTool(), Build(), new()));
        var admin = AgentToolTestContext.ReadJson(asAdmin);

        // Assert
        Assert.Equal(2, admin.GetProperty("members").GetArrayLength());
        Assert.Equal("i-1", Assert.Single(admin.GetProperty("invitations").EnumerateArray()).GetProperty("invitationId").GetString());
        Assert.DoesNotContain("hash", asAdmin, StringComparison.Ordinal);
        Assert.False(asMember.TryGetProperty("invitations", out _));
        Assert.False(asMember.GetProperty("youAreAdmin").GetBoolean());
    }

    [Fact]
    public async Task ListMyAccountMembers_AnswersACallerInNoAccount_AndRefusesSomeoneWhoIsNotSignedIn()
    {
        // Arrange
        _account.Alter<AccountMembersPart>(part => part.Members.RemoveAt(0));

        // Act
        var none = await AgentToolTestContext.InvokeAsync(new ListMyAccountMembersTool(), Build(), new());
        var anonymous = await AgentToolTestContext.InvokeAsync(new ListMyAccountMembersTool(), Build(signedIn: false), new());
        var someoneElses = await AgentToolTestContext.InvokeAsync(new ListMyAccountMembersTool(), Build(), new() { ["accountId"] = "contoso" });

        // Assert
        Assert.Equal(MyAccountMemberToolResults.NotAMember, none);
        Assert.Equal(AccountsAIToolBase.NotAllowedMessage, anonymous);
        Assert.StartsWith("Nothing was done: 'accountId' is not an argument", someoneElses, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InviteMyAccountMember_InvitesForTheAdminsOwnAccount_AndNeverReturnsTheLink()
    {
        // Act
        var result = await AgentToolTestContext.InvokeAsync(new InviteMyAccountMemberTool(), Build(), new() { ["email"] = "ana@northwind.example", ["role"] = "Admin", ["message"] = "Welcome" });
        _account.Alter<AccountMembersPart>(part => part.Members[0].Role = AccountMemberRole.Member);
        var asMember = await AgentToolTestContext.InvokeAsync(new InviteMyAccountMemberTool(), Build(), new() { ["email"] = "bo@northwind.example" });

        // Assert
        var request = Assert.Single(_invited);
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("northwind", request.AccountId);
        Assert.Equal(AccountMemberRole.Admin, request.Role);
        Assert.Equal(AgentToolTestContext.UserName, request.InvitedBy);
        Assert.Equal("ana@northwind.example", json.GetProperty("email").GetString());
        Assert.DoesNotContain("secret-token", result, StringComparison.Ordinal);
        Assert.DoesNotContain("invitations/", result, StringComparison.Ordinal);
        Assert.Equal(MyAccountMemberToolResults.NotAnAdmin, asMember);
    }

    [Fact]
    public async Task RevokeMyAccountInvitation_TakesBackTheAccountsOwnInvitation_AndAnswersAnotherAccountsAsNotFound()
    {
        // Arrange
        _invitations.Add(new AccountInvitation { ItemId = "i-1", AccountId = "northwind", Email = "new@northwind.example", State = AccountInvitationState.Pending });
        _invitations.Add(new AccountInvitation { ItemId = "i-9", AccountId = "contoso", Email = "x@contoso.example", State = AccountInvitationState.Pending });

        // Act
        var revoked = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new RevokeMyAccountInvitationTool(), Build(), new() { ["invitationId"] = "i-1" }));
        var others = await AgentToolTestContext.InvokeAsync(new RevokeMyAccountInvitationTool(), Build(), new() { ["invitationId"] = "i-9" });

        // Assert
        Assert.True(revoked.GetProperty("revoked").GetBoolean());
        Assert.Equal(AccountInvitationState.Revoked, _invitations[0].State);
        Assert.StartsWith("Nothing was changed: your account has no invitation with the id 'i-9'.", others, StringComparison.Ordinal);
        Assert.Equal(AccountInvitationState.Pending, _invitations[1].State);
    }

    private readonly Dictionary<string, ContentItem> _extra = new(StringComparer.Ordinal);

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions _) => id switch
            {
                "northwind" => _account,
                "contoso" => _other,
                "contact-1" => _contact,
                _ => _extra.GetValueOrDefault(id),
            });
        contentManager.Setup(manager => manager.NewAsync(It.IsAny<string>()))
            .ReturnsAsync((string type) =>
            {
                var item = new ContentItem { ContentItemId = "new-account", ContentType = type };
                item.Weld(new TitlePart());

                return item;
            });
        contentManager.Setup(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()))
            .Callback((ContentItem item, VersionOptions _) =>
            {
                _created = item;
                _actions.Add("create");
            })
            .ReturnsAsync(true);
        contentManager.Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>())).Callback(() => _actions.Add("update")).Returns(Task.CompletedTask);
        contentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).Callback(() => _actions.Add("validate")).ReturnsAsync(() => _validation);
        contentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).Callback(() => _actions.Add("publish")).ReturnsAsync(true);
        contentManager.Setup(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>())).Callback(() => _actions.Add("saveDraft")).Returns(Task.CompletedTask);
        services.AddSingleton(contentManager.Object);

        var accountType = Definition("Account", "TitlePart", "AccountPart", "AccountMembersPart", "AccountEmailDomainsPart");
        var contactType = Definition("Contact");
        var blogType = Definition("Blog", "ListPart");

        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => name switch
            {
                "Account" => accountType,
                "Contact" => contactType,
                "Blog" => blogType,
                _ => null,
            });
        definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync([accountType, contactType, blogType]);
        services.AddSingleton(definitions.Object);

        var typeProvider = new Mock<IAccountContentTypeProvider>();
        typeProvider.Setup(provider => provider.GetAccountTypesAsync()).ReturnsAsync([accountType]);
        typeProvider.Setup(provider => provider.IsAccountTypeAsync(It.IsAny<string>())).ReturnsAsync((string type) => type == "Account");
        typeProvider.Setup(provider => provider.IsAccountChildType(It.IsAny<ContentTypeDefinition>())).Returns((ContentTypeDefinition definition) => definition?.Name == "Contact");
        services.AddSingleton(typeProvider.Object);
        services.AddScoped<AccountPickerRules>();

        var members = new Mock<IAccountMemberService>();
        members.Setup(service => service.FindAccountAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => _account.Get<AccountMembersPart>(nameof(AccountMembersPart)).FindMember(userId) is null ? null : _account);
        services.AddSingleton(members.Object);

        var invitations = new Mock<IAccountInvitationService>();
        invitations.Setup(service => service.ListForAccountAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string accountId, CancellationToken _) => _invitations.Where(invitation => invitation.AccountId == accountId).ToList());
        invitations.Setup(service => service.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => _invitations.FirstOrDefault(invitation => invitation.ItemId == id));
        invitations.Setup(service => service.RevokeAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, string _, CancellationToken _) =>
            {
                var invitation = _invitations.FirstOrDefault(entry => entry.ItemId == id && entry.State == AccountInvitationState.Pending);

                if (invitation is not null)
                {
                    invitation.State = AccountInvitationState.Revoked;
                }

                return invitation;
            });
        invitations.Setup(service => service.InviteAsync(It.IsAny<AccountInvitationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((AccountInvitationRequest request, CancellationToken _) =>
            {
                _invited.Add(request);

                return new AccountInvitationResult
                {
                    Invitation = new AccountInvitation { ItemId = "i-new", AccountId = request.AccountId, Email = request.Email, Role = request.Role, ExpiresUtc = DateTime.UtcNow.AddDays(14) },
                    Token = "secret-token",
                };
            });
        services.AddSingleton(invitations.Object);
        services.AddScoped<AccountMemberPages>();

        return services.BuildServiceProvider();
    }

    private static ContentTypeDefinition Definition(string name, params string[] parts)
        => new(
            name,
            name,
            parts.Select(part => new ContentTypePartDefinition(part, new ContentPartDefinition(part, [], new JsonObject()), new JsonObject())),
            new JsonObject { ["ContentTypeSettings"] = new JsonObject { ["Versionable"] = false } });
}

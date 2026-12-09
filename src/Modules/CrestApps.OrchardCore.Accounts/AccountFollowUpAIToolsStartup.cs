using CrestApps.Core.AI;
using CrestApps.OrchardCore.Accounts.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Accounts;

/// <summary>
/// Registers the account record AI tools whenever the Accounts and AI features are on: creating or renaming an account,
/// and placing a record such as a contact in an account. Both check the content permissions of the content editor, with
/// the account or the record as the resource.
/// </summary>
[Feature(AccountsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AccountRecordsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountRecordsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AccountRecordsAIToolsStartup(IStringLocalizer<AccountRecordsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveAccountTool>(SaveAccountTool.TheName)
            .WithTitle(S["Save Account"])
            .WithDescription(S["Creates an account (a business or household) of an account type, or renames one, and publishes it unless a draft is asked for. Members, locations, team and e-mail domains are set with their own tools afterwards."])
            .WithCategory(S["Accounts"])
            .Selectable();

        services.AddCoreAITool<SetRecordAccountTool>(SetRecordAccountTool.TheName)
            .WithTitle(S["Set Record Account"])
            .WithDescription(S["Places a record that can belong to an account, such as a contact, in an account, moves it to another account, or takes it out of its account, as the Account picker on the record's editor does."])
            .WithCategory(S["Accounts"])
            .Selectable();
    }
}

/// <summary>
/// Registers the account e-mail domains AI tool whenever the Account E-mail Domains and AI features are on. It needs
/// <c>EditContent</c> on the account.
/// </summary>
[Feature(AccountsConstants.EmailDomainsFeature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class EmailDomainsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailDomainsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmailDomainsAIToolsStartup(IStringLocalizer<EmailDomainsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetAccountEmailDomainsTool>(SetAccountEmailDomainsTool.TheName)
            .WithTitle(S["Set Account Email Domains"])
            .WithDescription(S["Sets the e-mail domains whose people belong to an account (such as contoso.com), replacing the stored list, so a message or request from an address on one of them is filed under the account. A public mail provider's domain, or one another account lists, is refused."])
            .WithCategory(S["Accounts"])
            .Selectable();
    }
}

/// <summary>
/// Registers the self-service account member AI tools whenever the Account Members and AI features are on. They act
/// only for the signed-in person, on the account they are a member of, as the Account members page of their storefront
/// account does; inviting asks for approval, since it e-mails the person invited.
/// </summary>
[Feature(AccountsConstants.MembersFeature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyAccountMembersAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyAccountMembersAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyAccountMembersAIToolsStartup(IStringLocalizer<MyAccountMembersAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyAccountMembersTool>(ListMyAccountMembersTool.TheName)
            .WithTitle(S["List My Account Members"])
            .WithDescription(S["Lists the members of the signed-in person's own account (the business or household they buy for) with their role, and, for an account admin, the invitations still waiting. It takes no account and works only for the person asking."])
            .WithCategory(S["My Account"])
            .Selectable();

        services.AddCoreAITool<InviteMyAccountMemberTool>(InviteMyAccountMemberTool.TheName)
            .WithTitle(S["Invite My Account Member"])
            .WithDescription(S["For an admin of the signed-in person's own account: e-mails an invitation to join the account as a Member or Admin. The link works for 14 days and goes only to the person invited."])
            .WithCategory(S["My Account"])
            .AsExternal()
            .Selectable();

        services.AddCoreAITool<RevokeMyAccountInvitationTool>(RevokeMyAccountInvitationTool.TheName)
            .WithTitle(S["Revoke My Account Invitation"])
            .WithDescription(S["For an admin of the signed-in person's own account: takes back a waiting invitation to join the account, so its link stops working."])
            .WithCategory(S["My Account"])
            .Selectable();
    }
}

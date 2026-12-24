using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Accounts.AI;
using CrestApps.OrchardCore.Accounts.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Contents;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Accounts;

/// <summary>
/// Registers the account search and account reading AI tools whenever the Accounts and AI features are on. The search
/// needs <c>ListContent</c> and searches only the account types the caller may view, as the account picker's search does;
/// reading an account needs <c>ViewContent</c> on it, as the account's page does.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListAccountsTool>(ListAccountsTool.TheName)
            .WithTitle(S["List accounts"])
            .WithDescription(S["Finds accounts (businesses and households) by name across every account content type and returns ID, name, type, status, member count, locations and owner. Use it to get the account ID; use getAccount for the account's members, locations and team."])
            .WithCategory(S["Accounts"])
            .AsRead()
            .RequirePolicy<ListAccountsPolicy>()
            .Selectable();

        services.AddCoreAITool<GetAccountTool>(GetAccountTool.TheName)
            .WithTitle(S["Get account"])
            .WithDescription(S["Returns one account (a business or household) by its ID from listAccounts: name, type, whether it is published or has unpublished changes, when it was created and changed, and, when its type has them, its members (the users who sign in for it, with their role), its locations with their addresses (and which one is the billing location), its owner and account team, and the e-mail domains whose people belong to it. Use it to answer questions about an account and before changing its members, locations or team; it reads what the account's page shows, not the raw content item."])
            .WithCategory(S["Accounts"])
            .AsRead()
            .RequirePolicy<ViewAccountPolicy>()
            .Selectable();
    }
}

/// <summary>
/// Registers the account members AI tool whenever the Account Members and AI features are on. It needs
/// <c>ManageAccountMembers</c> and <c>EditContent</c> on the account, and asks for approval, because members are who may
/// act and buy for the account.
/// </summary>
[Feature(AccountsConstants.MembersFeature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MembersAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MembersAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MembersAIToolsStartup(IStringLocalizer<MembersAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetAccountMembersTool>(SetAccountMembersTool.TheName)
            .WithTitle(S["Set account members"])
            .WithDescription(S["Replaces the users who sign in for an account and their role (Member or Admin), by user name or email. Each user must exist and can belong to one account only; the tool fails without changing anything when one does not qualify."])
            .WithCategory(S["Accounts"])
            .AsSecurity()
            .RequirePolicy<EditAccountMembersPolicy>()
            .Selectable();
    }
}

/// <summary>
/// Registers the account location AI tools whenever the Account Locations and AI features are on. Both need
/// <c>EditContent</c> on the account; removing a location asks for approval.
/// </summary>
[Feature(AccountsConstants.LocationsFeature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class LocationsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocationsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public LocationsAIToolsStartup(IStringLocalizer<LocationsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SaveAccountLocationTool>(SaveAccountLocationTool.TheName)
            .WithTitle(S["Save account location"])
            .WithDescription(S["Adds a named location to an account or updates one by its location ID, after checking the address against its country's rules."])
            .WithCategory(S["Accounts"])
            .AsWrite()
            .RequirePolicy<EditAccountPolicy>()
            .Selectable();

        services.AddCoreAITool<DeleteAccountLocationTool>(DeleteAccountLocationTool.TheName)
            .WithTitle(S["Delete account location"])
            .WithDescription(S["Removes a location from an account by its location ID. Orders and work orders that already used it keep their copy of the address."])
            .WithCategory(S["Accounts"])
            .AsDestructive()
            .RequirePolicy<EditAccountPolicy>()
            .Selectable();
    }
}

/// <summary>
/// Registers the account team AI tool whenever the Account Team and AI features are on. Who looks after an account is
/// security critical, so the tool needs <see cref="AccountsPermissions.ManageAccountTeams"/>, as the team editor does,
/// and what editing the account needs.
/// </summary>
[Feature(AccountsConstants.TeamFeature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class TeamAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TeamAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TeamAIToolsStartup(IStringLocalizer<TeamAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetAccountTeamTool>(SetAccountTeamTool.TheName)
            .WithTitle(S["Set account team"])
            .WithDescription(S["Sets the staff member who owns an account and the other staff on its account team, by staff member ID. Find the IDs with the staff search tool first."])
            .WithCategory(S["Accounts"])
            .AsSecurity()
            .RequirePolicy<EditAccountTeamPolicy>()
            .Selectable();
    }
}

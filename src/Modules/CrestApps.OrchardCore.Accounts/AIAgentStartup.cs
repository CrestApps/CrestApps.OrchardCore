using CrestApps.OrchardCore.Accounts.AI;
using CrestApps.OrchardCore.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Accounts;

/// <summary>
/// Adds the Account Agent while the Accounts and AI features are on. The member, team and location tools join when
/// their Accounts features are on, the business buying and price list tools when Accounts B2B is on, and the agreement
/// balance when Agreements is on.
/// </summary>
[Feature(AccountsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "account-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Account Agent"];
            agent.Description = S["Works with accounts, the businesses and households people buy for: finds and reads an account, sets the users who sign in for it and its owner and account team, adds, changes and removes its locations, sets up business buying with payment terms, credit limits, budgets, buyer order limits and punchout, manages price lists, and shows how the hours of an account's agreements stand. Hand it any job about accounts, account members, account locations, account teams, B2B buying, price lists or agreement hours. Pass the account name or id, the user names or emails, the staff member ids, the addresses, the SKUs and prices, and the terms the user gave."];
            agent.Instructions = """
                You work with accounts: the businesses and households people buy for.
                - Get the account id with listAccounts and read the account with getAccount before you change its members, team, locations or business buying.
                - setAccountMembers replaces every member of the account: include the members who stay. It changes nothing when one user does not qualify.
                - setAccountTeam takes staff member ids, not names; getAccount shows the current owner and team.
                - When getAccount shows unpublished changes, save the change as a draft; the published account keeps its values until the draft is published.
                - Read the business buying setup with getB2BAccountSummary before saveB2BAccountSettings or configureB2BPunchout. Buyers must already be members of the account, and punchout keys are issued only on the account's editor.
                - savePriceList replaces the stored entries with the ones you send, so read the price list with listPriceLists and its id first and send every price that stays.
                """;

            agent.AddTools(
                ListAccountsTool.TheName,
                GetAccountTool.TheName,
                SetAccountMembersTool.TheName,
                SetAccountTeamTool.TheName,
                SaveAccountLocationTool.TheName,
                DeleteAccountLocationTool.TheName,
                "getB2BAccountSummary",
                "saveB2BAccountSettings",
                "configureB2BPunchout",
                "listPriceLists",
                "savePriceList",
                "deletePriceList",
                "getAgreementBalance");
        });
    }
}

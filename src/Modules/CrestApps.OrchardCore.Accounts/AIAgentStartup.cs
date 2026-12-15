using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Accounts.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Accounts;

/// <summary>
/// Adds the Account Agent while the Accounts and AI features are on. The member, team, location and e-mail domain tools
/// join when their Accounts features are on, and the business buying and price list tools when Accounts B2B is on. The
/// agreements of an account are the Agreements Agent's.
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
            agent.Description = S["Works with accounts, the businesses and households people buy for: finds and reads an account, creates or renames one, sets the users who sign in for it, its owner and account team and the e-mail domains its people write from, adds, changes and removes its locations, places a record such as a contact in an account, sets up business buying with payment terms, credit limits, budgets, buyer order limits and punchout, and manages price lists. Hand it any job about accounts, account members, account locations, account teams, account e-mail domains, which account a contact belongs to, B2B buying or price lists. Pass the account name or id, the user names or emails, the staff member ids, the addresses, the domains, the SKUs and prices, and the terms the user gave."];
            agent.Instructions = """
                You work with accounts: the businesses and households people buy for.
                - Get the account id with listAccounts and read the account with getAccount before you change its name, members, team, locations, e-mail domains or business buying.
                - saveAccount creates an account (give the account type when the site has more than one) or renames one; set its members, locations and team with their own tools afterwards.
                - setAccountMembers and setAccountEmailDomains replace the whole list: include what stays. setAccountMembers changes nothing when one user does not qualify.
                - setRecordAccount places a record such as a contact in an account, moves it, or takes it out with an empty accountId.
                - setAccountTeam takes staff member ids, not names; getAccount shows the current owner and team.
                - When getAccount shows unpublished changes, save the change as a draft; the published account keeps its values until the draft is published.
                - Read the business buying setup with getB2BAccountSummary before saveB2BAccountSettings or configureB2BPunchout. Buyers must already be members of the account, and punchout keys are issued only on the account's editor.
                - savePriceList replaces the stored entries with the ones you send, so read the price list with listPriceLists and its id first and send every price that stays.
                - listRecords and getRecord read the records other features keep for accounts; agreements and their hours are the agreements agent's work.
                """;

            agent.AddTools(
                ListAccountsTool.TheName,
                GetAccountTool.TheName,
                SaveAccountTool.TheName,
                SetAccountMembersTool.TheName,
                SetAccountTeamTool.TheName,
                SetAccountEmailDomainsTool.TheName,
                SaveAccountLocationTool.TheName,
                DeleteAccountLocationTool.TheName,
                SetRecordAccountTool.TheName,
                "getB2BAccountSummary",
                "saveB2BAccountSettings",
                "configureB2BPunchout",
                "listPriceLists",
                "savePriceList",
                "deletePriceList",
                "listRecords",
                "getRecord");

            agent.AddSupportingTools("staffFind");
        });
    }
}

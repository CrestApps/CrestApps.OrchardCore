namespace CrestApps.OrchardCore.Accounts;

/// <summary>
/// The names the Accounts module and the modules that extend an account share.
/// </summary>
public static class AccountsConstants
{
    /// <summary>
    /// The id of the Accounts feature.
    /// </summary>
    public const string Feature = "CrestApps.OrchardCore.Accounts";

    /// <summary>
    /// The id of the Account Members feature: the users who sign in for an account.
    /// </summary>
    public const string MembersFeature = "CrestApps.OrchardCore.Accounts.Members";

    /// <summary>
    /// The id of the Account Locations feature: the addresses an account has.
    /// </summary>
    public const string LocationsFeature = "CrestApps.OrchardCore.Accounts.Locations";

    /// <summary>
    /// The feature that keeps the staff who look after an account: its owner and its account team.
    /// </summary>
    public const string TeamFeature = "CrestApps.OrchardCore.Accounts.Team";

    /// <summary>
    /// The source recorded when Account Members puts an account's admin in the role of
    /// <see cref="Models.AccountMembersOptions.AdministratorRoleName"/>, for <c>IRoleGrantService</c>; the grant's id is
    /// the account's content item id.
    /// </summary>
    public const string AdministratorRoleGrantSource = "Account";

    /// <summary>
    /// The rate-limit group of sending account invitations from the members page, held per signed-in user when Orchard
    /// Core's Rate Limits feature is on: each invitation sends an e-mail.
    /// </summary>
    public const string InvitationsRateLimitGroup = "account-invitations";

    /// <summary>
    /// The YesSql collection of account invitations.
    /// </summary>
    public const string InvitationsCollectionName = "AccountInvitations";

    /// <summary>
    /// The feature that keeps the e-mail domains an account's people write from.
    /// </summary>
    public const string EmailDomainsFeature = "CrestApps.OrchardCore.Accounts.EmailDomains";

    /// <summary>
    /// The technical names of the content parts an account is made of.
    /// </summary>
    public static class ContentParts
    {
        /// <summary>
        /// The part that makes a content type an account type.
        /// </summary>
        public const string Account = "AccountPart";

        /// <summary>
        /// The part that holds the users who sign in for an account.
        /// </summary>
        public const string Members = "AccountMembersPart";

        /// <summary>
        /// The part that holds the staff who look after an account.
        /// </summary>
        public const string Team = "AccountTeamPart";

        /// <summary>
        /// The part that holds an account's addresses.
        /// </summary>
        public const string Locations = "AccountLocationsPart";

        /// <summary>
        /// The part holding an account's e-mail domains.
        /// </summary>
        public const string EmailDomains = "AccountEmailDomainsPart";

        /// <summary>
        /// Orchard Core's list part, which holds an account's contacts.
        /// </summary>
        public const string List = "ListPart";
    }

    /// <summary>
    /// The technical names of the content types the Accounts module creates.
    /// </summary>
    public static class ContentTypes
    {
        /// <summary>
        /// The account type created when the feature is enabled.
        /// </summary>
        public const string Account = "Account";
    }

    /// <summary>
    /// The reference types that name an account on records kept outside the content store.
    /// </summary>
    public static class ReferenceTypes
    {
        /// <summary>
        /// Names an account, such as on a transaction's parent reference: the account the record ultimately
        /// belongs to.
        /// </summary>
        public const string Account = "Account";
    }

    /// <summary>
    /// The names of the routes the Accounts module maps.
    /// </summary>
    public static class RouteNames
    {
        /// <summary>
        /// The account search behind the account pickers.
        /// </summary>
        public const string Search = "CrestApps.Accounts.Search";
    }
}

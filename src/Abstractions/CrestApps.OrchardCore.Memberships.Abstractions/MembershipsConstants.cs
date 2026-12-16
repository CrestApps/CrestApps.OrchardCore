namespace CrestApps.OrchardCore.Memberships;

public static class MembershipsConstants
{
    public const string Feature = "CrestApps.OrchardCore.Memberships";

    /// <summary>
    /// The YesSql collection that holds memberships.
    /// </summary>
    public const string CollectionName = "Memberships";

    /// <summary>
    /// The YesSql collection that holds check-ins.
    /// </summary>
    public const string VisitsCollectionName = "MembershipVisits";

    /// <summary>
    /// The site settings group of the membership settings (Settings › Commerce › Memberships).
    /// </summary>
    public const string SettingsGroupId = "memberships";

    /// <summary>
    /// The source name that memberships' role grants are recorded under.
    /// </summary>
    public const string RoleGrantSourceName = "Membership";

    /// <summary>
    /// The request group of Orchard Core's Rate Limits that adding and removing the people a membership covers is tagged
    /// with: each person added gets a card of their own.
    /// </summary>
    public const string PeopleRateLimitGroup = "membership-people";

    /// <summary>
    /// The number of characters of a member card number.
    /// </summary>
    public const int CardNumberLength = 10;

    public static class Recipes
    {
        /// <summary>
        /// The recipe step that adds or updates memberships.
        /// </summary>
        public const string Memberships = "Memberships";
    }

    public static class NotificationTypes
    {
        /// <summary>
        /// A membership is about to end, and its buyer can renew it.
        /// </summary>
        public const string RenewalDue = "MembershipRenewalDue";
    }
}

namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The layers of the reference company. Each is set up on its own or with others; a layer brings the ones it needs.
/// </summary>
public static class ReferenceLayers
{
    /// <summary>
    /// Settings, roles and logins, staff and teams, accounts and their contacts, and customers.
    /// </summary>
    public const string Core = "core";

    /// <summary>
    /// Products, stock in two locations, suppliers and purchase orders, orders, refunds and returns, gift cards and coupons.
    /// </summary>
    public const string Sales = "sales";

    /// <summary>
    /// Invoices in every state, recurring plans, agreements, payments, credit, late fees and the rules for chasing them.
    /// </summary>
    public const string Money = "money";

    /// <summary>
    /// Time sheets, time off, pay profiles, pay items and garnishments, the pay runs of three months and who approves them.
    /// </summary>
    public const string People = "people";

    /// <summary>
    /// Tickets, articles and visits.
    /// </summary>
    public const string Service = "service";

    /// <summary>
    /// Leads, opportunities, what was done and is planned with them, and who doesn't want to be contacted.
    /// </summary>
    public const string Crm = "crm";

    /// <summary>
    /// Courses, who has to take them by when, how far everyone is, and certificates.
    /// </summary>
    public const string Learning = "learning";
}

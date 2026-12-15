namespace CrestApps.OrchardCore.Psa.Portal;

/// <summary>
/// The names the PSA portal uses.
/// </summary>
public static class PsaPortalConstants
{
    /// <summary>
    /// The PSA Portal feature.
    /// </summary>
    public const string Feature = "CrestApps.OrchardCore.Psa.Portal";

    /// <summary>
    /// The Knowledge Base feature, whose help center is a section of the portal. The Knowledge Base has no abstractions
    /// project to hold its constant, and a module never uses a type of another module's assembly.
    /// </summary>
    public const string KnowledgeBaseFeature = "CrestApps.OrchardCore.KnowledgeBase";

    /// <summary>
    /// The page whose sections make the portal (<c>AddPageSection</c>).
    /// </summary>
    public const string PageName = "PsaPortal";

    /// <summary>
    /// The rate-limit group of the portal administrators' posts, per signed-in user.
    /// </summary>
    public const string RateLimitGroup = "psa-portal";

    /// <summary>
    /// The portal's sections.
    /// </summary>
    public static class Sections
    {
        /// <summary>The requester's requests (Tickets Portal).</summary>
        public const string MyRequests = "MyRequests";

        /// <summary>The service catalog: ticket types, then categories (Tickets Portal).</summary>
        public const string RequestService = "RequestService";

        /// <summary>The help center (Knowledge Base).</summary>
        public const string HelpCenter = "HelpCenter";

        /// <summary>The requests of the account waiting for its administrator's approval.</summary>
        public const string Approvals = "Approvals";

        /// <summary>The account's portal users, for its administrators.</summary>
        public const string People = "People";

        /// <summary>
        /// The account's invoices (Invoicing).
        /// </summary>
        public const string MyInvoices = "MyInvoices";

        /// <summary>
        /// The account's agreements and their balances (Agreements).
        /// </summary>
        public const string Agreements = "Agreements";

        /// <summary>
        /// The account's projects, milestones and change orders (Project Portal).
        /// </summary>
        public const string Projects = "Projects";

        /// <summary>
        /// The estimates sent to the account (Invoicing Estimates).
        /// </summary>
        public const string Quotes = "Quotes";

        /// <summary>
        /// The user's account on the site (<c>/account</c>, Users My Account), with every page the modules add to it.
        /// </summary>
        public const string Account = "Account";
    }
}
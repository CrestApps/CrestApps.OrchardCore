namespace CrestApps.OrchardCore.ProfessionalServices.Portal;

static partial class ProfessionalServicesPortalConstants
{
    /// <summary>
    /// The ids of the account menu's items the portal shows. The modules that add them keep the ids to themselves.
    /// </summary>
    public static class AccountMenuItems
    {
        /// <summary>The account's overview (Users My Account).</summary>
        public const string Home = "account-home";

        /// <summary>The requester's requests (Tickets Portal).</summary>
        public const string Requests = "account-tickets";

        /// <summary>The members of the user's account (Account Members).</summary>
        public const string Members = "account-members";

        /// <summary>The invoices (Invoicing).</summary>
        public const string Invoices = "account-invoices";

        /// <summary>The estimates (Invoicing Estimates).</summary>
        public const string Estimates = "account-estimates";

        /// <summary>The start of the id of a page the portal itself adds to the menu; the section's name follows.</summary>
        public const string PagePrefix = "account-portal-";
    }
}

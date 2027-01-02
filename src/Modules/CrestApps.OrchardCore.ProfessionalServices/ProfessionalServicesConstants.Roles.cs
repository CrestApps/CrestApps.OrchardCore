namespace CrestApps.OrchardCore.ProfessionalServices;

static partial class ProfessionalServicesConstants
{
    /// <summary>
    /// The roles of the Professional Services setup recipe that code names.
    /// </summary>
    public static class Roles
    {
        /// <summary>
        /// The role of the people at a customer account who manage its portal users: the account's admins are put in
        /// it, so Orchard Core's two-factor setting for specific roles reaches them.
        /// </summary>
        public const string PortalAdministrator = "Portal Administrator";
    }
}

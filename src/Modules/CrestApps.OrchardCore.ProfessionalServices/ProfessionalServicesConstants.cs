namespace CrestApps.OrchardCore.ProfessionalServices;

/// <summary>
/// The names the Professional Services module uses.
/// </summary>
public static class ProfessionalServicesConstants
{
    /// <summary>
    /// The Professional Services features.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The Professional Services feature.
        /// </summary>
        public const string ProfessionalServices = "CrestApps.OrchardCore.ProfessionalServices";
    }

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

    /// <summary>
    /// The name of the Professional Services setup recipe.
    /// </summary>
    public const string RecipeName = "ProfessionalServices";

    /// <summary>
    /// The id of the Settings > Professional services group.
    /// </summary>
    public const string SettingsGroupId = "professional-services";
}

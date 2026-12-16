namespace CrestApps.OrchardCore.Psa;

/// <summary>
/// The names the PSA module uses.
/// </summary>
public static class PsaConstants
{
    /// <summary>
    /// The PSA features.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The PSA feature.
        /// </summary>
        public const string Psa = "CrestApps.OrchardCore.Psa";
    }

    /// <summary>
    /// The roles of the PSA setup recipe that code names.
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
    /// The name of the PSA setup recipe.
    /// </summary>
    public const string RecipeName = "Psa";

    /// <summary>
    /// The id of the Settings > PSA group.
    /// </summary>
    public const string SettingsGroupId = "psa";
}

namespace CrestApps.OrchardCore.Assets;

static partial class AssetsConstants
{
    /// <summary>
    /// The workflow events of the Assets module.
    /// </summary>
    public static class Events
    {
        /// <summary>
        /// A software license was created.
        /// </summary>
        public const string SoftwareLicenseCreated = "SoftwareLicenseCreated";

        /// <summary>
        /// A software license was changed.
        /// </summary>
        public const string SoftwareLicenseUpdated = "SoftwareLicenseUpdated";

        /// <summary>
        /// A software license was deleted.
        /// </summary>
        public const string SoftwareLicenseDeleted = "SoftwareLicenseDeleted";

        /// <summary>
        /// A software license is about to expire; raised by each step of its follow-up.
        /// </summary>
        public const string SoftwareLicenseExpiring = "SoftwareLicenseExpiring";

        /// <summary>
        /// An asset's warranty is about to end; raised by each step of its follow-up.
        /// </summary>
        public const string AssetWarrantyExpiring = "AssetWarrantyExpiring";
    }
}

namespace CrestApps.OrchardCore.Assets;

static partial class AssetsConstants
{
    /// <summary>
    /// The kinds of follow-up the Assets module registers when the Follow-ups feature is on. They are stored on every
    /// follow-up, so they never change.
    /// </summary>
    public static class FollowUpKinds
    {
        /// <summary>
        /// An asset's warranty ends soon.
        /// </summary>
        public const string WarrantyEnding = "AssetWarrantyEnding";

        /// <summary>
        /// A software license expires soon.
        /// </summary>
        public const string SoftwareLicenseExpiring = "SoftwareLicenseExpiring";
    }
}

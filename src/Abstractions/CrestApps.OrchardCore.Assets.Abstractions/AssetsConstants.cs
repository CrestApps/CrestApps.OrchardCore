namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// The constants of the Assets module.
/// </summary>
public static class AssetsConstants
{
    /// <summary>
    /// The YesSql collection assets are stored in.
    /// </summary>
    public const string CollectionName = "Assets";

    /// <summary>
    /// The source of the calendars and the owner kind of the stock locations assets own.
    /// </summary>
    public const string Source = "Asset";

    /// <summary>
    /// The record kind of an asset: what a record reference to an asset names. It is stored in every reference, so it
    /// never changes.
    /// </summary>
    public const string RecordKind = "Asset";

    /// <summary>
    /// The calendar type of a schedulable asset, from the Calendars Resources feature.
    /// </summary>
    public const string EquipmentCalendarType = "Equipment";

    /// <summary>
    /// The feature identifiers.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Assets: types, assets, hierarchy, meters and warranty.
        /// </summary>
        public const string Assets = "CrestApps.OrchardCore.Assets";

        /// <summary>
        /// Fleet: vehicles and equipment as schedulable resources, with van stock.
        /// </summary>
        public const string Fleet = "CrestApps.OrchardCore.Assets.Fleet";

        /// <summary>
        /// Relationships: configuration items linked to each other (depends on, runs on, connected to, installed on,
        /// contains, backed up by), shown on the asset's page with what a failure would impact.
        /// </summary>
        public const string Relationships = "CrestApps.OrchardCore.Assets.Relationships";

        /// <summary>
        /// Software: software licenses with their seats, expiry, account and the assets they are installed on.
        /// </summary>
        public const string Software = "CrestApps.OrchardCore.Assets.Software";

        /// <summary>
        /// Discovery: assets kept up to date from other systems by external key, without overwriting what people set.
        /// </summary>
        public const string Discovery = "CrestApps.OrchardCore.Assets.Discovery";
    }

    /// <summary>
    /// The record kind of a software license.
    /// </summary>
    public const string SoftwareLicenseRecordKind = "SoftwareLicense";

    /// <summary>
    /// The recipe and deployment step of software licenses.
    /// </summary>
    public const string SoftwareLicensesRecipeStep = "SoftwareLicenses";

    /// <summary>
    /// How many days before its last day a software license is shown as expiring soon in the list.
    /// </summary>
    public const int ExpiringSoonDays = 30;

    /// <summary>
    /// The deepest an impact query follows relationships.
    /// </summary>
    public const int MaxImpactDepth = 10;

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

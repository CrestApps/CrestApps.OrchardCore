namespace CrestApps.OrchardCore.Banking.AchOrigination;

/// <summary>
/// Names shared by ACH Origination and the features that send ACH files through it.
/// </summary>
public static class AchOriginationConstants
{
    /// <summary>
    /// The YesSql collection that holds the files, their entries and the returns.
    /// </summary>
    public const string CollectionName = "AchOrigination";

    /// <summary>
    /// The name of the recipe step, and of the deployment step, that carries originator profiles.
    /// </summary>
    public const string ProfilesRecipeStepName = "AchOriginatorProfiles";

    /// <summary>
    /// The folder of the tenant's encrypted file store that holds the bank files.
    /// </summary>
    public const string FileStoreFolder = "AchFiles";

    /// <summary>
    /// The data protection purpose of the stored bank files. Never change it: files stored with it could not be read.
    /// </summary>
    public const string FileProtectionPurpose = "Banking.AchFiles";

    /// <summary>
    /// The data protection purpose of the corrected data of a notice of change, which can be a full account number.
    /// Never change it: notices stored with it could not be applied.
    /// </summary>
    public const string CorrectedDataPurpose = "Banking.AchCorrectedData";

    /// <summary>
    /// The settings group of Banking, under Settings.
    /// </summary>
    public const string SettingsGroupId = "banking";

    /// <summary>
    /// The notification type of a bank file a data pipeline delivered that could not be recorded as sent.
    /// </summary>
    public const string UnconfirmedFileNotificationType = "AchFileUnconfirmed";

    /// <summary>
    /// The feature ids.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// ACH Origination: originator profiles, the file registry, returns and notices of change.
        /// </summary>
        public const string AchOrigination = "CrestApps.OrchardCore.Banking.AchOrigination";
    }
}

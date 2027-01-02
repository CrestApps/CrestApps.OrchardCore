namespace CrestApps.OrchardCore.Banking.EftOrigination;

/// <summary>
/// Names shared by EFT Origination and the features that send EFT files through it.
/// </summary>
public static class EftOriginationConstants
{
    /// <summary>
    /// The name of the recipe and deployment step that carries EFT originators.
    /// </summary>
    public const string ProfilesRecipeStepName = "EftOriginatorProfiles";

    /// <summary>
    /// The feature ids.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// EFT Origination: originators, and the file formats they send.
        /// </summary>
        public const string EftOrigination = "CrestApps.OrchardCore.Banking.EftOrigination";
    }

    /// <summary>
    /// The names of the built-in file formats.
    /// </summary>
    public static class Formats
    {
        /// <summary>
        /// Canada: Payments Canada Standard 005.
        /// </summary>
        public const string Cpa005 = "Cpa005";
    }
}

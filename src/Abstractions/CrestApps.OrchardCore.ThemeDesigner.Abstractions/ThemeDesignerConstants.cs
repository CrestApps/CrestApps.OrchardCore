namespace CrestApps.OrchardCore.ThemeDesigner;

/// <summary>
/// Names shared by the Theme Designer module and the modules that integrate with it.
/// </summary>
public static class ThemeDesignerConstants
{
    /// <summary>
    /// The path, under the tenant, that serves the stylesheets and scripts of the profile the signed-in user previews.
    /// </summary>
    public const string PreviewResourcesRoutePrefix = "appearance-and-styling/preview";

    /// <summary>
    /// The path, under the tenant, that serves the stylesheets and scripts of the published profile.
    /// </summary>
    public const string PublishedResourcesRoutePrefix = "appearance-and-styling/published";

    /// <summary>
    /// The name of the recipe step that brings profiles, and of the deployment step that exports them.
    /// </summary>
    public const string RecipeStepName = "AppearanceProfiles";

    /// <summary>
    /// The feature identifiers of the Theme Designer module.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The Theme Designer feature.
        /// </summary>
        public const string ThemeDesigner = "CrestApps.OrchardCore.ThemeDesigner";

        /// <summary>
        /// The feature that adds widgets to appearance profiles, and a page for the site's layers they are in.
        /// </summary>
        public const string Layers = "CrestApps.OrchardCore.ThemeDesigner.Layers";
    }
}

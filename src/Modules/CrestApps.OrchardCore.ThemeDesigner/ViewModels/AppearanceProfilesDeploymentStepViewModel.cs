namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// The settings of the appearance profiles deployment step.
/// </summary>
public class AppearanceProfilesDeploymentStepViewModel
{
    /// <summary>
    /// Gets or sets whether the site that receives the profiles also publishes the one that is published here.
    /// </summary>
    public bool PublishOnImport { get; set; }
}

namespace CrestApps.OrchardCore.ThemeDesigner.Storage;

/// <summary>
/// Where the module keeps the history of the templates and site resources.
/// </summary>
internal static class ThemeDesignerStorage
{
    /// <summary>
    /// The YesSql collection of the versions. They can be large, so they have tables of their own.
    /// </summary>
    public const string CollectionName = "ThemeDesigner";
}

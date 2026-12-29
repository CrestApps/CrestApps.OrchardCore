using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner;

/// <summary>
/// The permissions an appearance profile is checked against. For templates, stylesheets and scripts they are the
/// permissions of the modules that own them, matched by name, so a designer can change and publish only what they could
/// change by hand. Widgets have one of their own.
/// </summary>
public static class ThemeDesignerPermissions
{
    /// <summary>
    /// Orchard Core's Templates permission: change the front-end shape templates.
    /// </summary>
    public static readonly Permission ManageTemplates = new("ManageTemplates", LocalizationSource.Create("Manage templates", typeof(ThemeDesignerPermissions)), isSecurityCritical: true);

    /// <summary>
    /// Orchard Core's Admin Templates permission: change the admin shape templates.
    /// </summary>
    public static readonly Permission ManageAdminTemplates = new("ManageAdminTemplates", LocalizationSource.Create("Manage admin templates", typeof(ThemeDesignerPermissions)), isSecurityCritical: true);

    /// <summary>
    /// Change the widgets of appearance profiles. Someone also needs the permissions for the content type of a widget.
    /// </summary>
    public static readonly Permission ManageWidgets = new("ManageAppearanceWidgets", LocalizationSource.Create("Manage the widgets of appearance profiles", typeof(ThemeDesignerPermissions)));
}

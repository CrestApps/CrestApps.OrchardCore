using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// The permissions of the Outbound Rules module.
/// </summary>
public static class OutboundRulesPermissions
{
    /// <summary>
    /// Lets a user change the site's own stricter values and confirm that the rules were reviewed.
    /// </summary>
    public static readonly Permission ManageOutboundRules = new(
        "ManageOutboundRules",
        LocalizationSource.Create("Manage the rules for outbound calls and texts", typeof(OutboundRulesPermissions)));

    /// <summary>
    /// Lets a user read the stored decisions, the rules in force, and check a number.
    /// </summary>
    public static readonly Permission ViewOutboundDecisions = new(
        "ViewOutboundDecisions",
        LocalizationSource.Create("View the decisions about outbound calls and texts", typeof(OutboundRulesPermissions)),
        [ManageOutboundRules]);

    /// <summary>
    /// Lets a user place one refused call or text anyway, with a reason, when the rule allows an override.
    /// </summary>
    public static readonly Permission OverrideOutboundRules = new(
        "OverrideOutboundRules",
        LocalizationSource.Create("Override a refused outbound call or text", typeof(OutboundRulesPermissions)),
        isSecurityCritical: true);
}

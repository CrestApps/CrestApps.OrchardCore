using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// Adds the rules, their decisions and their settings to the admin menu.
/// </summary>
internal sealed class OutboundRulesAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _area = new()
    {
        { "area", OutboundRulesConstants.FeatureId },
    };

    private static readonly RouteValueDictionary _settings = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", OutboundRulesConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRulesAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundRulesAdminMenu(IStringLocalizer<OutboundRulesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Interaction center"], "80", interactionCenter => interactionCenter
                .AddClass("interaction-center")
                .Id("interactionCenter")
                .Add(S["Outbound rules"], S["Outbound rules"].PrefixPosition(), outboundRules => outboundRules
                    .AddClass("outbound-rules")
                    .Id("outboundRules")
                    .Add(S["Check a number"], "1", check => check
                        .AddClass("outbound-number-check")
                        .Id("outboundNumberCheck")
                        .Action("Index", "OutboundNumberCheck", _area)
                        .Permission(OutboundRulesPermissions.ViewOutboundDecisions)
                        .LocalNav()
                    )
                    .Add(S["Decisions"], "2", decisions => decisions
                        .AddClass("outbound-decisions")
                        .Id("outboundDecisions")
                        .Action("Index", "OutboundDecisions", _area)
                        .Permission(OutboundRulesPermissions.ViewOutboundDecisions)
                        .LocalNav()
                    )
                    .Add(S["Check past decisions"], "4", audits => audits
                        .AddClass("outbound-audits")
                        .Id("outboundAudits")
                        .Action("Index", "OutboundAudits", _area)
                        .Permission(OutboundRulesPermissions.ViewOutboundDecisions)
                        .LocalNav()
                    )
                    .Add(S["Rules"], "3", rules => rules
                        .AddClass("outbound-rule-list")
                        .Id("outboundRuleList")
                        .Action("Index", "OutboundRules", _area)
                        .Permission(OutboundRulesPermissions.ViewOutboundDecisions)
                        .LocalNav()
                    )
                ),
                priority: 1)
            .Add(S["Settings"], settings => settings
                .Add(S["Outbound rules"], S["Outbound rules"].PrefixPosition(), outboundRules => outboundRules
                    .AddClass("outbound-rules-settings")
                    .Id("outboundRulesSettings")
                    .Action("Index", "Admin", _settings)
                    .Permission(OutboundRulesPermissions.ManageOutboundRules)
                    .LocalNav()
                )
            );

        return ValueTask.CompletedTask;
    }
}

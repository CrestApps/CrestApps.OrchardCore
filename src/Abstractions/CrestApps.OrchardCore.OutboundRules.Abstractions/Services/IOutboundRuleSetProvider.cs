using CrestApps.OrchardCore.OutboundRules.Data;

namespace CrestApps.OrchardCore.OutboundRules.Services;

/// <summary>
/// Gives the rules in force.
/// </summary>
public interface IOutboundRuleSetProvider
{
    /// <summary>
    /// Returns the rules that come with the platform. They are read once.
    /// </summary>
    OutboundRuleSet GetRuleSet();
}

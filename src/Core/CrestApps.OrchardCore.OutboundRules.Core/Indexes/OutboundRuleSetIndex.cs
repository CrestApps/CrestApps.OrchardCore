using YesSql.Indexes;

namespace CrestApps.OrchardCore.OutboundRules.Core.Indexes;

/// <summary>
/// Finds the rules of a version.
/// </summary>
public sealed class OutboundRuleSetIndex : MapIndex
{
    /// <summary>
    /// The longest version.
    /// </summary>
    public const int VersionLength = 64;

    /// <summary>
    /// Gets or sets the version of the rules.
    /// </summary>
    public string Version { get; set; }
}

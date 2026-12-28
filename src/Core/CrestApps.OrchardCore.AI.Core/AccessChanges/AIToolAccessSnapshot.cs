using CrestApps.OrchardCore.AI.Core.Services;

namespace CrestApps.OrchardCore.AI.Core.AccessChanges;

/// <summary>
/// An access setting of a record as it stands, compared before and after a save.
/// </summary>
/// <param name="Value">The setting as JSON; settings with the same value are not a change.</param>
/// <param name="Level">The effective rule, when the setting is one; a change is a loosening when it lets in more.</param>
/// <param name="Baseline">The effective rule when the setting is not set, compared with a setting added or removed.</param>
/// <param name="Loosens">For a setting that is not a rule, decides from the before and after values whether a change lets in more.</param>
public readonly record struct AIToolAccessSnapshot(
    string Value,
    AIToolAccessLevel? Level = null,
    AIToolAccessLevel? Baseline = null,
    Func<string, string, bool> Loosens = null);

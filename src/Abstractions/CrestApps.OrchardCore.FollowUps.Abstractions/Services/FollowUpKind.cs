using System.Text.Json.Serialization;
using CrestApps.OrchardCore.FollowUps.Models;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// A kind of follow-up a module registers with <c>services.AddFollowUpKind&lt;THandler&gt;(name, ...)</c>, such as a
/// proposal follow-up: its name, what people see, its default schedule and send window, and the handler that sends a
/// step.
/// </summary>
public sealed class FollowUpKind
{
    /// <summary>
    /// Gets or sets the stored name, a follow-up's <see cref="FollowUp.Kind"/>; it never changes. Letters, digits,
    /// underscores and hyphens.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what people see, such as "Proposal follow-up".
    /// </summary>
    [JsonIgnore]
    public LocalizationSource DisplayName { get; set; }

    /// <summary>
    /// Gets or sets what the follow-up is for, shown on the settings page.
    /// </summary>
    [JsonIgnore]
    public LocalizationSource Description { get; set; }

    /// <summary>
    /// Gets or sets the handler that sends a step, an <see cref="IFollowUpKindHandler"/> registered as itself; or
    /// <see langword="null"/> for a kind whose steps only start the Follow-up Due workflow event and the observers, and wait
    /// while no observer sends them, such as while the Workflows feature is off.
    /// </summary>
    [JsonIgnore]
    public Type HandlerType { get; set; }

    /// <summary>
    /// Gets or sets whether the kind is on until the site changes it.
    /// </summary>
    public bool EnabledByDefault { get; set; } = true;

    /// <summary>
    /// Gets or sets whether the steps come before the anchor instead of after it, such as the reminders 7 days and 1 day
    /// before a trial ends. Its offsets are still written as positive times, and a step that was already due when the
    /// follow-up is scheduled is left out.
    /// </summary>
    public bool BeforeAnchor { get; set; }

    /// <summary>
    /// Gets or sets the default step offsets, such as 2, 5 and 10 days after the anchor, or before it when
    /// <see cref="BeforeAnchor"/> is set.
    /// </summary>
    public IList<TimeSpan> DefaultOffsets { get; set; } = [];

    /// <summary>
    /// Gets or sets the default send window. Defaults to 9:00 to 17:00 in the site's time zone.
    /// </summary>
    public FollowUpSendWindow DefaultSendWindow { get; set; } = new()
    {
        From = TimeSpan.FromHours(9),
        To = TimeSpan.FromHours(17),
    };

    /// <summary>
    /// Gets the settings a site starts with.
    /// </summary>
    /// <returns>The default settings.</returns>
    public FollowUpKindSettings GetDefaultSettings()
        => new()
        {
            Enabled = EnabledByDefault,
            Offsets = [.. DefaultOffsets ?? []],
            SendWindow = DefaultSendWindow?.Clone() ?? new(),
        };
}

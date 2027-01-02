using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Subscriptions.Core.Workflows.Events;

/// <summary>
/// Raised when a subscription was changed to another plan or another price.
/// </summary>
public sealed class SubscriptionPlanChangedEvent : SubscriptionEventBase
{
    /// <summary>
    /// The workflow event name.
    /// </summary>
    public const string EventName = "SubscriptionPlanChangedEvent";

    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionPlanChangedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SubscriptionPlanChangedEvent(IStringLocalizer<SubscriptionPlanChangedEvent> stringLocalizer)
        => S = stringLocalizer;

    /// <inheritdoc/>
    protected override IStringLocalizer Localizer => S;

    /// <inheritdoc/>
    public override string Name => EventName;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Subscription Plan Changed Event"];
}

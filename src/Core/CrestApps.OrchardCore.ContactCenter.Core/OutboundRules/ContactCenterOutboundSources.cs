namespace CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;

/// <summary>
/// Names the ways the Contact Center reaches somebody by phone.
/// </summary>
public static class ContactCenterOutboundSources
{
    /// <summary>
    /// A call an agent starts from a record a dialer profile offered them.
    /// </summary>
    public const string PreviewDial = "contact-center.preview-dial";

    /// <summary>
    /// A call the dialer places by itself.
    /// </summary>
    public const string PacedDial = "contact-center.paced-dial";

    /// <summary>
    /// A call back to somebody who asked for it.
    /// </summary>
    public const string Callback = "contact-center.callback";

    /// <summary>
    /// A call in progress that goes to another number, also for a consult first.
    /// </summary>
    public const string Transfer = "contact-center.transfer";

    /// <summary>
    /// A call in progress that a menu sends to another number.
    /// </summary>
    public const string MenuTransfer = "contact-center.menu-transfer";

    /// <summary>
    /// A supervisor who listens in on their own telephone.
    /// </summary>
    public const string Supervision = "contact-center.supervision";
}

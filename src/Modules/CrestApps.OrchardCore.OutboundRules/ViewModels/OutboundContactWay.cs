namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// The ways a person can be contacted that have rules of their own.
/// </summary>
public enum OutboundContactWay
{
    /// <summary>
    /// A person dials.
    /// </summary>
    CallByPerson,

    /// <summary>
    /// A dialer dials, and a person talks.
    /// </summary>
    CallByDialer,

    /// <summary>
    /// The AI agent calls and talks.
    /// </summary>
    CallByAI,

    /// <summary>
    /// A person writes a text.
    /// </summary>
    TextByPerson,

    /// <summary>
    /// The platform sends a text by itself.
    /// </summary>
    AutomatedText,
}

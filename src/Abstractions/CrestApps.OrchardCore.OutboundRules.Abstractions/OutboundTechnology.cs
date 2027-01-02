namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// How a contact is made and who speaks. A contact can be several: an AI call placed by the platform is
/// <see cref="AutomatedDialing"/>, <see cref="ArtificialVoice"/> and <see cref="AIConversation"/>.
/// </summary>
[Flags]
public enum OutboundTechnology
{
    /// <summary>
    /// Nothing is known, which is treated as automated.
    /// </summary>
    None = 0,

    /// <summary>
    /// A person chose this number and started the contact themselves.
    /// </summary>
    HumanDialed = 1,

    /// <summary>
    /// The platform chose the number and the moment.
    /// </summary>
    AutomatedDialing = 2,

    /// <summary>
    /// A synthetic voice speaks.
    /// </summary>
    ArtificialVoice = 4,

    /// <summary>
    /// A recording plays.
    /// </summary>
    PrerecordedVoice = 8,

    /// <summary>
    /// An AI holds the conversation.
    /// </summary>
    AIConversation = 16,

    /// <summary>
    /// One text goes to many people.
    /// </summary>
    BulkMessage = 32,
}

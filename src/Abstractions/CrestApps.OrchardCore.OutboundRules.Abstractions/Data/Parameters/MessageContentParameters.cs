namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.MessageContent"/>.
/// </summary>
public sealed class MessageContentParameters
{
    /// <summary>
    /// Gets or sets a value indicating whether the text has to say who sends it.
    /// </summary>
    public bool NameSender { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the text has to say how to stop it.
    /// </summary>
    public bool OptOutLine { get; set; }
}

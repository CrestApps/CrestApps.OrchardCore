namespace CrestApps.OrchardCore.Omnichannel.Voice.Models;

/// <summary>
/// What the outbound rules ask of an automated call, kept on its activity from the moment it's dialed until it ended.
/// </summary>
public sealed class OutboundCallDuties
{
    /// <summary>
    /// Gets or sets the key of the attempt the call is.
    /// </summary>
    public string AttemptKey { get; set; }

    /// <summary>
    /// Gets or sets the kinds of the duties, such as saying that an artificial voice speaks.
    /// </summary>
    public IList<string> Kinds { get; set; } = [];
}

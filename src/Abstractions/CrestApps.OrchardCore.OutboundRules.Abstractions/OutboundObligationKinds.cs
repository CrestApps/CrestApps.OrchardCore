namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// The duties a decision can carry.
/// </summary>
public static class OutboundObligationKinds
{
    /// <summary>
    /// Say, before anything else, that an AI or an artificial voice speaks.
    /// </summary>
    public const string DiscloseArtificialVoice = "disclose-artificial-voice";

    /// <summary>
    /// Say who is calling and how to call back.
    /// </summary>
    public const string IdentifyCaller = "identify-caller";

    /// <summary>
    /// Say that the call is recorded.
    /// </summary>
    public const string DiscloseRecording = "disclose-recording";

    /// <summary>
    /// Ask everyone on the call before it is recorded.
    /// </summary>
    public const string RecordingConsentOfAll = "recording-consent-of-all";

    /// <summary>
    /// Name the sender in the text.
    /// </summary>
    public const string NameSender = "name-sender";

    /// <summary>
    /// Say in the text how to stop further texts.
    /// </summary>
    public const string OptOutLine = "opt-out-line";

    /// <summary>
    /// Offer a way to stop during an automated call.
    /// </summary>
    public const string OptOutMechanism = "opt-out-mechanism";

    /// <summary>
    /// Play the identification message when nobody is connected to an answered call within this many seconds.
    /// </summary>
    public const string AbandonedCallMessage = "abandoned-call-message";

    /// <summary>
    /// Let the call ring at least this many seconds.
    /// </summary>
    public const string MinimumRingSeconds = "minimum-ring-seconds";
}

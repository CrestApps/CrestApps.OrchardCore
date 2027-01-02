namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// The technologies the wording of a consent can name.
/// </summary>
public static class ConsentTechnologies
{
    /// <summary>
    /// The platform chooses the number and the moment.
    /// </summary>
    public const string AutomatedDialing = "AutomatedDialing";

    /// <summary>
    /// A synthetic voice, an AI's included.
    /// </summary>
    public const string ArtificialVoice = "ArtificialVoice";

    /// <summary>
    /// A recording.
    /// </summary>
    public const string PrerecordedVoice = "PrerecordedVoice";

    /// <summary>
    /// Gets every technology.
    /// </summary>
    public static IReadOnlyList<string> All { get; } = [AutomatedDialing, ArtificialVoice, PrerecordedVoice];
}

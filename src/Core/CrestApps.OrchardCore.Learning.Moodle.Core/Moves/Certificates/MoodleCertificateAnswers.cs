namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;

/// <summary>
/// The questions about certificates and badges and what can be answered. Another answer is the id of a certification.
/// </summary>
public static class MoodleCertificateAnswers
{
    /// <summary>
    /// A certification is made with its name.
    /// </summary>
    public const string New = "new";

    /// <summary>
    /// It is left out.
    /// </summary>
    public const string None = "none";

    /// <summary>
    /// Gets the question about a certificate activity or a badge.
    /// </summary>
    /// <param name="kind">Its table.</param>
    /// <param name="id">Its id.</param>
    /// <returns>The key of the question.</returns>
    public static string For(string kind, string id)
        => $"certificates:{kind}:{id}";
}

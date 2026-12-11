namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// What is wrong with a survey's technical name.
/// </summary>
public enum SurveyNameProblem
{
    /// <summary>
    /// Nothing.
    /// </summary>
    None,

    /// <summary>
    /// It holds something else than lowercase letters, digits and dashes, or is too long.
    /// </summary>
    Invalid,

    /// <summary>
    /// Another survey uses it.
    /// </summary>
    Taken,
}

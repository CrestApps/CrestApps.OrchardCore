using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Surveys;

/// <summary>
/// The permissions of Learning Surveys.
/// </summary>
public static class LearningSurveysPermissions
{
    /// <summary>
    /// Decide who is asked about completed courses, when, and with which survey.
    /// </summary>
    public static readonly Permission ManageTrainingEvaluations = new("ManageTrainingEvaluations", LocalizationSource.Create("Manage training evaluation", typeof(LearningSurveysPermissions)));
}

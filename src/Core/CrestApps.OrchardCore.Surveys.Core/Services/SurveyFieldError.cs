namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// A problem with one field of a posted editor.
/// </summary>
/// <param name="Field">The field, such as <c>Name</c>.</param>
/// <param name="Message">What is wrong, in plain words.</param>
public sealed record SurveyFieldError(string Field, string Message);

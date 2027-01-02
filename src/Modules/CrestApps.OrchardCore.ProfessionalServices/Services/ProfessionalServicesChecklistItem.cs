using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.ProfessionalServices.Services;

/// <summary>
/// A step of the checklist as the Get Started page shows it.
/// </summary>
/// <param name="Key">The key of the step.</param>
/// <param name="Title">The title.</param>
/// <param name="Hint">What the step asks for.</param>
/// <param name="Url">The address of the page that does it.</param>
/// <param name="IsDone">Whether it is done.</param>
public sealed record ProfessionalServicesChecklistItem(string Key, LocalizedString Title, LocalizedString Hint, string Url, bool IsDone);

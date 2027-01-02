using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// A field of an activity that was refused.
/// </summary>
/// <param name="Field">The field's name.</param>
/// <param name="Message">Why it was refused.</param>
public sealed record ActivityFieldError(string Field, LocalizedString Message);
